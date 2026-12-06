using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Net;

internal enum LinkState
{
    Unlinked,
    AwaitingApproval,
    Linked,
}

internal sealed class LanternLink : IDisposable
{
    private static readonly TimeSpan ClaimInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan UploadTimeout = TimeSpan.FromMinutes(2);

    private readonly LanternSettingsStore store;
    private readonly IPluginLog log;
    private readonly Action<string> openInBrowser;
    private readonly CancellationTokenSource disposal = new();
    private readonly PublicVenueCache publicVenues = new(() => DateTimeOffset.UtcNow);
    private bool isAskingForPublicVenues;
    private readonly AnnouncementBoard announcements = new(() => DateTimeOffset.UtcNow);
    private volatile bool isAskingForAnnouncements;
    private IReadOnlyList<Announcement>? answered;
    private HttpClient http;
    private HttpClient uploads;
    private LanternClient client;
    private CancellationTokenSource? linking;
    private string? reportedKey;
    private (string Key, PublicVenueList List)? weighed;
    private bool isListed;
    private ulong playing;
    private string? character;
    private ulong playingOn;
    private string? gameAccount;
    private bool pairsAreDue = true;

    public LanternLink(LanternSettingsStore store, Action<string> openInBrowser, IPluginLog log)
    {
        this.store = store;
        this.openInBrowser = openInBrowser;
        this.log = log;
        Settings = store.Load();
        (http, uploads, client) = ConnectTo(Settings);
        if (Settings.RefreshSecret is not null)
        {
            State = LinkState.Linked;
            Run(RefreshAsync);
        }
    }

    public LanternSettings Settings { get; private set; }

    public LinkState State { get; private set; }

    public string? CodeToApprove { get; private set; }

    public string? ApprovalPage { get; private set; }

    // The website refused the link for now: the Discord account is new, so a character must be verified on the Lodestone first.
    public bool WaitsForTheLodestone { get; private set; }

    public Me? Me { get; private set; }

    public IReadOnlyList<VenueSighting> Here { get; private set; } = [];

    // Null until Lantern has answered. Nothing about this character's whereabouts is sent unless it is true.
    public bool? CharacterIsAdded { get; private set; }

    public bool IsPlayingACharacter => character is not null;

    public string? LastProblem { get; private set; }

    public IReadOnlyList<AttestedEstate> Vouched { get; private set; } = [];

    // Why Lantern turned the house list down, such as a character not yet verified on the Lodestone.
    public string? VouchRefused { get; private set; }

    // Null until Lantern has answered.
    public IReadOnlyList<Pair>? Pairs { get; private set; }

    public string? PairsNotice { get; private set; }

    public bool HasAPublicVenueAt(StageLocation location) => publicVenues.Lists(location);

    // Cheap to call every frame: Lantern is asked only when the list held has grown old.
    public void KeepPublicVenuesCurrent()
    {
        if (State != LinkState.Linked || CharacterIsAdded != true || isAskingForPublicVenues || !publicVenues.IsDue)
        {
            return;
        }

        isAskingForPublicVenues = true;
        Run(async () =>
        {
            try
            {
                publicVenues.Keep(await client.FetchPublicVenuesAsync(publicVenues.HeldVersion, disposal.Token));
            }
            catch
            {
                publicVenues.AskedInVain();
                throw;
            }
            finally
            {
                isAskingForPublicVenues = false;
            }
        });
    }

    public IReadOnlyList<Announcement> Announcements => announcements.Showing;

    public void PutAway(Announcement announcement) => announcements.PutAway(announcement.Id);

    // Cheap to call every frame, on the framework thread, which alone touches the board. Each new one goes to tell once.
    public void KeepAnnouncementsCurrent(Action<Announcement> tell)
    {
        switch (Interlocked.Exchange(ref answered, null))
        {
            case { } fresh:
                foreach (var arrived in announcements.Keep(fresh))
                {
                    tell(arrived);
                }

                break;
            case null when isAskingForAnnouncements is false && announcements.IsDue:
                AskForAnnouncements();
                break;
        }
    }

    private void AskForAnnouncements()
    {
        isAskingForAnnouncements = true;
        var asked = client;
        Task.Run(async () =>
        {
            try
            {
                Volatile.Write(ref answered, await asked.FetchAnnouncementsAsync(disposal.Token));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception failure)
            {
                log.Debug("Lantern, unasked: {Problem}", failure.Message);
            }
            finally
            {
                isAskingForAnnouncements = false;
            }
        });
        announcements.Asking();
    }

    public bool CanVouch => State == LinkState.Linked && CharacterIsAdded == true && Settings.VouchForHouses;

    public void VouchForHouses(bool vouch) => Remember(Settings with { VouchForHouses = vouch });

    public void VouchFor(IReadOnlyList<OwnedEstate> estates)
    {
        if (!CanVouch || estates.Count == 0)
        {
            return;
        }

        Run(async () =>
        {
            try
            {
                Vouched = await client.AttestEstatesAsync(estates, disposal.Token);
                VouchRefused = null;
            }
            catch (LanternException refused)
            {
                VouchRefused = refused.Message;
                throw;
            }
        });
    }

    // Whether the workshop shows the account adult content, as the website's Privacy and security page sets it. Only an
    // account confirmed as an adult can be shown it, so for anyone else there is nothing to change.
    public void ShowAdult(bool shows)
    {
        if (State != LinkState.Linked || Me is not { IsAdult: true, Adulthood: { } adulthood } || adulthood.ShowsAdult == shows)
        {
            return;
        }

        Run(async () =>
        {
            await client.ShowAdultAsync(shows, disposal.Token);
            if (Me is { Adulthood: { } current } me)
            {
                Me = me with { Adulthood = current with { ShowsAdult = shows } };
            }
        });
    }

    public void UseServer(string address)
    {
        if (State != LinkState.Unlinked || !Uri.TryCreate(address, UriKind.Absolute, out _))
        {
            return;
        }

        Remember(Settings with { ServerAddress = address });
        http.Dispose();
        uploads.Dispose();
        (http, uploads, client) = ConnectTo(Settings);
        announcements.Forget();
    }

    // The character being played goes with the request, so approving it on the website links the device and adds the character at once.
    public void BeginLinking(string name, string nickname = "")
    {
        if (State != LinkState.Unlinked)
        {
            return;
        }

        linking = CancellationTokenSource.CreateLinkedTokenSource(disposal.Token);
        (State, LinkedWithACharacter) = (LinkState.AwaitingApproval, character is not null);
        var cancellation = linking.Token;
        Run(() => LinkAsync(name, nickname, cancellation));
    }

    public bool LinkedWithACharacter { get; private set; }

    public void Unlink()
    {
        if (Settings.RefreshSecret is { } refreshSecret)
        {
            var leaving = client;
            Run(() => leaving.ForgetThisDeviceAsync(refreshSecret, disposal.Token));
        }

        ForgetTheLink();
    }

    private void ForgetTheLink()
    {
        linking?.Cancel();
        client.RefreshSecret = null;
        Remember(Settings with { RefreshSecret = null });
        (State, CodeToApprove, ApprovalPage, Me, Here, reportedKey, CharacterIsAdded) = (LinkState.Unlinked, null, null, null, [], null, null);
        WaitsForTheLodestone = false;
        publicVenues.Forget();
        Vouched = [];
        (Pairs, PairsNotice, pairsAreDue) = (null, null, true);
    }

    public void OpenApprovalPage()
    {
        if (ApprovalPage is { } page)
        {
            openInBrowser(page);
        }
    }

    // The website is served from Lantern's own address: signing in, approving links and naming characters happen there.
    public void OpenLightbox(string page = "")
    {
        if (WebPageOrNothing($"{Settings.ServerAddress.TrimEnd('/')}/{page}") is { } address)
        {
            openInBrowser(address);
        }
    }

    private static string? WebPageOrNothing(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var page) && (page.Scheme == Uri.UriSchemeHttp || page.Scheme == Uri.UriSchemeHttps)
            ? page.AbsoluteUri
            : null;

    public void Refresh() => Run(RefreshAsync);

    public void AddThisCharacter(string nickname)
    {
        if (character is not { } ident)
        {
            return;
        }

        Run(async () =>
        {
            await client.AddCharacterAsync(ident, nickname, disposal.Token);
            await CheckTheCharacterAsync();
        });
    }

    public void RedeemTroupeInvite(string code) => Run(async () =>
    {
        await client.RedeemTroupeInviteAsync(code, disposal.Token);
        await RefreshAsync();
    });

    public void RegisterVenue(Guid troupeId, string name, HouseAddress house, VenueYard? yard) => Run(async () =>
    {
        await client.RegisterVenueAsync(troupeId, name, house, yard, disposal.Token);
        await RefreshAsync();
    });

    // Cheap to call every frame: Lantern is asked once per link, and again after each change or refresh.
    public void KeepPairsCurrent()
    {
        if (State == LinkState.Linked && pairsAreDue)
        {
            pairsAreDue = false;
            RefreshPairs();
        }
    }

    public void RefreshPairs() => Run(async () => Pairs = await client.ListPairsAsync(disposal.Token));

    // Lantern answers the same whether or not anyone holds the handle, and so does this.
    public void AskToPair(string handle) => Run(async () =>
    {
        PairsNotice = null;
        await client.AskToPairAsync(handle, disposal.Token);
        PairsNotice = "Added. You're paired once they add your handle too.";
        await RefreshPairsAndMeAsync();
    });

    public void Unpair(Pair pair) => Run(async () =>
    {
        PairsNotice = null;
        await client.UnpairAsync(pair.Handle, disposal.Token);
        PairsNotice = pair.IsPaired ? "Unpaired." : "Request withdrawn.";
        await RefreshPairsAndMeAsync();
    });

    private async Task RefreshPairsAndMeAsync()
    {
        Pairs = await client.ListPairsAsync(disposal.Token);
        await RefreshAsync();
    }

    // One step for the player: their own house is made first if no pair has made it yet.
    public void RegisterAsOwnHouse(string name, HouseAddress house, VenueYard? yard) => Run(async () =>
    {
        var own = Me?.Troupes.FirstOrDefault(troupe => troupe.IsOwnHouse) ?? await client.MakeOwnHouseGroupAsync(disposal.Token);
        await client.RegisterVenueAsync(own.TroupeId, name, house, yard, disposal.Token);
        await RefreshAsync();
    });

    public Task<string> AccessTokenAsync(CancellationToken cancellation) => client.CurrentAccessTokenAsync(cancellation);

    public void EditLive(bool live) => Remember(Settings with { EditLive = live });

    public void Do(Func<LanternClient, CancellationToken, Task> work)
    {
        var asked = client;
        Run(() => work(asked, disposal.Token));
    }

    // Work the player did not ask for: a failure is written to the log and never shown to them.
    public void DoQuietly(Func<LanternClient, CancellationToken, Task> work)
    {
        var asked = client;
        Task.Run(async () =>
        {
            try
            {
                await work(asked, disposal.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception failure)
            {
                log.Debug("Lantern, unasked: {Problem}", failure.Message);
            }
        });
    }

    // Lantern hears about a place only when the player enters a house or a ward, and nothing when they leave.
    public void Notice(StageLocation location, ulong contentId, ulong accountId)
    {
        if (accountId != 0 && accountId != playingOn)
        {
            playingOn = accountId;
            gameAccount = CharacterIdent.OfGameAccount(accountId);
            client.GameAccount = gameAccount;
        }

        if (contentId != playing)
        {
            playing = contentId;
            character = contentId == 0 ? null : CharacterIdent.Of(contentId);
            client.Character = character;
            (CharacterIsAdded, Here, reportedKey) = (null, [], null);
            if (State == LinkState.Linked && character is not null)
            {
                Run(CheckTheCharacterAsync);
            }
        }

        KeepPublicVenuesCurrent();
        var key = Discovery.KeyFor(location);
        if (State != LinkState.Linked || CharacterIsAdded != true || key == reportedKey)
        {
            return;
        }

        if (key is null || !MayHoldAVenueForThePlayer(key))
        {
            (Here, reportedKey) = ([], null);
            return;
        }

        reportedKey = key;
        Run(() => LookUpAsync(key));
    }

    // Someone in no group has nothing to find at a place unless a public venue stands there, so Lantern is not told of it.
    private bool MayHoldAVenueForThePlayer(string key)
    {
        if (Me is { Troupes.Count: > 0 })
        {
            return true;
        }

        if (weighed != (key, publicVenues.List))
        {
            (weighed, isListed) = ((key, publicVenues.List), publicVenues.List.Lists(key));
        }

        return isListed;
    }

    public void Dispose()
    {
        disposal.Cancel();
        http.Dispose();
        uploads.Dispose();
    }

    // Uploads have a connection of their own: a large file on a slow line takes longer than anything else is given.
    private (HttpClient, HttpClient, LanternClient) ConnectTo(LanternSettings settings)
    {
        var address = new Uri(settings.ServerAddress.TrimEnd('/') + "/");
        var connection = new HttpClient { BaseAddress = address, Timeout = RequestTimeout };
        var uploading = new HttpClient { BaseAddress = address, Timeout = UploadTimeout };
        return (connection, uploading, new LanternClient(connection, () => DateTimeOffset.UtcNow, uploading) { RefreshSecret = settings.RefreshSecret, Character = character, GameAccount = gameAccount });
    }

    private async Task LinkAsync(string name, string nickname, CancellationToken cancellation)
    {
        try
        {
            var started = await client.StartLinkAsync(name, nickname, cancellation);
            CodeToApprove = started.UserCode;
            ApprovalPage = WebPageOrNothing(started.ApproveAt);
            OpenApprovalPage();
            var deadline = DateTimeOffset.UtcNow.AddSeconds(started.ExpiresInSeconds);

            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(ClaimInterval, cancellation);
                var claim = await client.ClaimLinkAsync(started.DeviceSecret, cancellation);
                WaitsForTheLodestone = claim.WaitsForTheLodestone;
                if (claim.RefreshSecret is not { } refreshSecret)
                {
                    continue;
                }

                client.RefreshSecret = refreshSecret;
                Remember(Settings with { RefreshSecret = refreshSecret });
                (State, CodeToApprove, ApprovalPage) = (LinkState.Linked, null, null);
                await RefreshAsync();
                return;
            }

            throw new LanternException(WaitsForTheLodestone ? LinkClaim.RanOutWaitingForTheLodestone : "The code expired before you approved it. Link again to get a new one.");
        }
        catch
        {
            if (State == LinkState.AwaitingApproval)
            {
                (State, CodeToApprove, ApprovalPage) = (LinkState.Unlinked, null, null);
            }

            throw;
        }
        finally
        {
            WaitsForTheLodestone = false;
        }
    }

    private async Task RefreshAsync()
    {
        Me = await client.DescribeMeAsync(disposal.Token);
        await CheckTheCharacterAsync();
        if (CharacterIsAdded == true && reportedKey is { } key)
        {
            await LookUpAsync(key);
        }
    }

    private async Task CheckTheCharacterAsync()
    {
        if (character is not { } asked)
        {
            return;
        }

        var added = await client.IsCharacterAddedAsync(disposal.Token);
        if (asked == character)
        {
            CharacterIsAdded = added;
        }
    }

    private async Task LookUpAsync(string key)
    {
        var hash = Discovery.Hash(key, Discovery.DayOf(DateTimeOffset.UtcNow));
        var sightings = await client.LookUpAsync(hash, disposal.Token);
        if (key == reportedKey)
        {
            Here = sightings;
        }
    }

    private void Remember(LanternSettings settings)
    {
        Settings = settings;
        store.Save(settings);
    }

    private void Run(Func<Task> work) => Task.Run(async () =>
    {
        try
        {
            await work();
            LastProblem = null;
        }
        catch (OperationCanceledException)
        {
        }
        catch (CharacterNotAddedException)
        {
            (CharacterIsAdded, Here, reportedKey) = (character is null ? null : false, [], null);
        }
        catch (NotLinkedException)
        {
            ForgetTheLink();
            LastProblem = "Lantern no longer knows this device. Link it again in Settings, on the Lantern tab.";
        }
        catch (Exception failure) when (failure is LanternException or HttpRequestException)
        {
            LastProblem = failure.Message;
            log.Warning("Lantern: {Problem}", failure.Message);
        }
        catch (Exception failure)
        {
            LastProblem = "Something went wrong while talking to Lantern. The details are in the plugin log (/xllog).";
            log.Error(failure, "Lantern work failed unexpectedly");
        }
    });
}
