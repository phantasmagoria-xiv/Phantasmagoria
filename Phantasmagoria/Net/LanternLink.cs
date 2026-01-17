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

    private readonly LanternSettingsStore store;
    private readonly IPluginLog log;
    private readonly Action<string> openInBrowser;
    private readonly Func<CharacterName?> nameOfThePlayedCharacter;
    private readonly CancellationTokenSource disposal = new();
    private HttpClient http;
    private LanternClient client;
    private CancellationTokenSource? linking;
    private string? reportedKey;
    private ulong playing;
    private string? character;

    public LanternLink(LanternSettingsStore store, Action<string> openInBrowser, Func<CharacterName?> nameOfThePlayedCharacter, IPluginLog log)
    {
        this.store = store;
        this.openInBrowser = openInBrowser;
        this.nameOfThePlayedCharacter = nameOfThePlayedCharacter;
        this.log = log;
        Settings = store.Load();
        (http, client) = ConnectTo(Settings);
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

    public Me? Me { get; private set; }

    public IReadOnlyList<VenueSighting> Here { get; private set; } = [];

    // Null until Lantern has answered. Nothing about this character's whereabouts is sent unless it is true.
    public bool? CharacterIsAdded { get; private set; }

    public bool IsPlayingACharacter => character is not null;

    public string? LastProblem { get; private set; }

    public void UseServer(string address)
    {
        if (State != LinkState.Unlinked || !Uri.TryCreate(address, UriKind.Absolute, out _))
        {
            return;
        }

        Remember(Settings with { ServerAddress = address });
        http.Dispose();
        (http, client) = ConnectTo(Settings);
    }

    public void BeginLinking()
    {
        if (State != LinkState.Unlinked)
        {
            return;
        }

        linking = CancellationTokenSource.CreateLinkedTokenSource(disposal.Token);
        State = LinkState.AwaitingApproval;
        var cancellation = linking.Token;
        Run(() => LinkAsync(cancellation));
    }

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
    }

    public void OpenApprovalPage()
    {
        if (ApprovalPage is { } page)
        {
            openInBrowser(page);
        }
    }

    private static string? WebPageOrNothing(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var page) && (page.Scheme == Uri.UriSchemeHttp || page.Scheme == Uri.UriSchemeHttps)
            ? page.AbsoluteUri
            : null;

    public void Refresh() => Run(RefreshAsync);

    public void AddThisCharacter()
    {
        if (character is not { } ident)
        {
            return;
        }

        var named = nameOfThePlayedCharacter();
        Run(async () =>
        {
            await client.AddCharacterAsync(ident, named, disposal.Token);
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

    public Task<string> AccessTokenAsync(CancellationToken cancellation) => client.CurrentAccessTokenAsync(cancellation);

    public void EditLive(bool live) => Remember(Settings with { EditLive = live });

    public void Do(Func<LanternClient, CancellationToken, Task> work)
    {
        var asked = client;
        Run(() => work(asked, disposal.Token));
    }

    // Lantern hears about a place only when the player enters a house or a ward, and nothing when they leave.
    public void Notice(StageLocation location, ulong contentId)
    {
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

        var key = Discovery.KeyFor(location);
        if (State != LinkState.Linked || CharacterIsAdded != true || key == reportedKey)
        {
            return;
        }

        reportedKey = key;
        if (key is null)
        {
            Here = [];
            return;
        }

        Run(() => LookUpAsync(key));
    }

    public void Dispose()
    {
        disposal.Cancel();
        http.Dispose();
    }

    private (HttpClient, LanternClient) ConnectTo(LanternSettings settings)
    {
        var connection = new HttpClient { BaseAddress = new Uri(settings.ServerAddress.TrimEnd('/') + "/"), Timeout = RequestTimeout };
        return (connection, new LanternClient(connection, () => DateTimeOffset.UtcNow) { RefreshSecret = settings.RefreshSecret, Character = character });
    }

    private async Task LinkAsync(CancellationToken cancellation)
    {
        try
        {
            var started = await client.StartLinkAsync(cancellation);
            CodeToApprove = started.UserCode;
            ApprovalPage = WebPageOrNothing(started.ApproveAt);
            OpenApprovalPage();
            var deadline = DateTimeOffset.UtcNow.AddSeconds(started.ExpiresInSeconds);

            while (DateTimeOffset.UtcNow < deadline)
            {
                await Task.Delay(ClaimInterval, cancellation);
                if (await client.ClaimLinkAsync(started.DeviceSecret, cancellation) is not { } refreshSecret)
                {
                    continue;
                }

                client.RefreshSecret = refreshSecret;
                Remember(Settings with { RefreshSecret = refreshSecret });
                (State, CodeToApprove, ApprovalPage) = (LinkState.Linked, null, null);
                await RefreshAsync();
                return;
            }

            throw new LanternException("The link code expired before it was approved.");
        }
        catch
        {
            if (State == LinkState.AwaitingApproval)
            {
                (State, CodeToApprove, ApprovalPage) = (LinkState.Unlinked, null, null);
            }

            throw;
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
            LastProblem = "Lantern no longer recognises this plugin. Link it again.";
        }
        catch (Exception failure) when (failure is LanternException or HttpRequestException)
        {
            LastProblem = failure.Message;
            log.Warning("Lantern: {Problem}", failure.Message);
        }
        catch (Exception failure)
        {
            LastProblem = "Something went wrong talking to Lantern; the plugin log has the details.";
            log.Error(failure, "Lantern work failed unexpectedly");
        }
    });
}
