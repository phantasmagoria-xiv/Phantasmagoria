using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Lantern;

// Uploads go by a connection of their own when one is given, with a deadline long enough for a large file on a slow line.
public sealed class LanternClient(HttpClient http, Func<DateTimeOffset> now, HttpClient? uploads = null)
{
    private static readonly TimeSpan RenewalMargin = TimeSpan.FromMinutes(1);
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private sealed record Claim(string Status, string? RefreshSecret, string? WaitingFor = null);

    private sealed record AccessGranted(string AccessToken, int ExpiresInSeconds);

    private sealed record Refusal(string? Error);

    private sealed record Published(long Revision);

    private sealed record Attestations(IReadOnlyList<AttestedEstate> Estates);

    private const string RevisionHeader = "x-tableau-revision";

    private enum Speaking
    {
        Unsigned,
        ForTheAccount,
        AsTheCharacter,
    }

    private sealed class HeldToken
    {
        public string? Value;
        public DateTimeOffset Expires;
    }

    private readonly HeldToken accountToken = new();
    private readonly HeldToken characterToken = new();

    public string? RefreshSecret
    {
        get;
        set
        {
            field = value;
            (accountToken.Value, characterToken.Value) = (null, null);
        }
    }

    // The character being played, as Lantern knows it. Anything about where the player is goes out under this character only.
    public string? Character
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                characterToken.Value = null;
            }
        }
    }

    // The game account the character plays on, as a digest. Operators use it to keep a banned player out under a new Discord account.
    public string? GameAccount { get; set; }

    public async Task<bool> IsCharacterAddedAsync(CancellationToken cancellation)
    {
        try
        {
            await CurrentAccessTokenAsync(cancellation);
            return true;
        }
        catch (CharacterNotAddedException)
        {
            return false;
        }
    }

    public async Task AddCharacterAsync(string ident, string nickname, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Post, "characters", () => JsonContent.Create(new { ident, nickname, gameAccount = GameAccount }, options: Wire), Speaking.ForTheAccount, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        characterToken.Value = null;
    }

    // The character being played comes with the request, so approving the link on the website adds it too.
    public Task<LinkStarted> StartLinkAsync(string name, string nickname, CancellationToken cancellation) =>
        SendAsync<LinkStarted>(
            HttpMethod.Post,
            "devices/link",
            new { name, character = Character, nickname = Character is null ? null : nickname, gameAccount = Character is null ? null : GameAccount },
            Speaking.Unsigned,
            cancellation);

    public async Task<LinkClaim> ClaimLinkAsync(string deviceSecret, CancellationToken cancellation)
    {
        var claim = await SendAsync<Claim>(HttpMethod.Post, "devices/claim", new { deviceSecret }, Speaking.Unsigned, cancellation);
        return new LinkClaim(claim.Status == "linked" ? claim.RefreshSecret : null, claim.WaitingFor == "lodestone");
    }

    public async Task ForgetThisDeviceAsync(string refreshSecret, CancellationToken cancellation)
    {
        using var response = await http.PostAsJsonAsync("v1/api/devices/unlink", new { refreshSecret }, Wire, cancellation);
        await ThrowIfRefusedAsync(response, cancellation);
    }

    public Task<Me> DescribeMeAsync(CancellationToken cancellation) =>
        SendAsync<Me>(HttpMethod.Get, "me", null, Speaking.ForTheAccount, cancellation);

    public Task<IReadOnlyList<Pair>> ListPairsAsync(CancellationToken cancellation) =>
        SendAsync<IReadOnlyList<Pair>>(HttpMethod.Get, "pairs", null, Speaking.ForTheAccount, cancellation);

    // The player's pauses and groups' own grants, as Lantern keeps them for every device of the account.
    public Task<IReadOnlyList<GroupChoiceOnLantern>> ListGroupChoicesAsync(CancellationToken cancellation) =>
        SendAsync<IReadOnlyList<GroupChoiceOnLantern>>(HttpMethod.Get, "me/group-choices", null, Speaking.ForTheAccount, cancellation);

    public async Task ChooseAboutGroupAsync(GroupChoiceOnLantern choice, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Put, $"me/group-choices/{choice.TroupeId}", () => JsonContent.Create(new { choice.Paused, choice.Grants }, options: Wire), Speaking.ForTheAccount, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
    }

    public Task<Pair> AskToPairAsync(string handle, CancellationToken cancellation) =>
        SendAsync<Pair>(HttpMethod.Post, "pairs", new { handle }, Speaking.ForTheAccount, cancellation);

    // Withdraws a request not yet answered, or ends a pair for both sides.
    public async Task UnpairAsync(string handle, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Delete, $"pairs/{Uri.EscapeDataString(handle)}", () => null, Speaking.ForTheAccount, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
    }

    // The account's own house, made now if no pair has made it yet.
    public Task<TroupeMembership> MakeOwnHouseGroupAsync(CancellationToken cancellation) =>
        SendAsync<TroupeMembership>(HttpMethod.Post, "me/own-house", null, Speaking.ForTheAccount, cancellation);

    public Task<TroupeMembership> RedeemTroupeInviteAsync(string code, CancellationToken cancellation) =>
        SendAsync<TroupeMembership>(HttpMethod.Post, "troupe-invites/redeem", new { code }, Speaking.ForTheAccount, cancellation);

    public Task<Venue> RegisterVenueAsync(Guid troupeId, string name, HouseAddress house, VenueYard? yard, CancellationToken cancellation) =>
        SendAsync<Venue>(HttpMethod.Post, $"troupes/{troupeId}/venues", new { name, house, yard }, Speaking.AsTheCharacter, cancellation);

    // A group's houses. Its Projection Anchors are listed with ListAnchorsAsync.
    public Task<IReadOnlyList<ListedVenue>> ListVenuesAsync(Guid troupeId, CancellationToken cancellation) =>
        SendAsync<IReadOnlyList<ListedVenue>>(HttpMethod.Get, $"troupes/{troupeId}/venues", null, Speaking.AsTheCharacter, cancellation);

    public Task<VenueDetail> DescribeVenueAsync(Guid venueId, CancellationToken cancellation) =>
        SendAsync<VenueDetail>(HttpMethod.Get, $"venues/{venueId}", null, Speaking.AsTheCharacter, cancellation);

    // A house or an anchor alike.
    public Task RenameVenueAsync(Guid venueId, string name, CancellationToken cancellation) =>
        SendWithoutAnswerAsync(HttpMethod.Put, $"venues/{venueId}/name", cancellation, new { name });

    // Making a house public is for whoever holds the claim on it, with a character verified on the Lodestone.
    public Task<ListedVenue> SetVenueVisibilityAsync(Guid venueId, bool isPublic, CancellationToken cancellation) =>
        SendAsync<ListedVenue>(HttpMethod.Put, $"venues/{venueId}/visibility", new { @public = isPublic }, Speaking.AsTheCharacter, cancellation);

    public Task SetListingAsync(Guid venueId, bool listed, string text, CancellationToken cancellation) =>
        SendWithoutAnswerAsync(HttpMethod.Put, $"venues/{venueId}/listing", cancellation, new { listed, text });

    public Task RemoveVenueAsync(Guid venueId, CancellationToken cancellation) => RemoveAsync($"venues/{venueId}", cancellation);

    public Task<IReadOnlyList<VenueSighting>> LookUpAsync(string hash, CancellationToken cancellation) =>
        SendAsync<IReadOnlyList<VenueSighting>>(HttpMethod.Post, "venues/lookup", new { hash }, Speaking.AsTheCharacter, cancellation);

    public Task<GroupAnchors> ListAnchorsAsync(Guid troupeId, CancellationToken cancellation) =>
        SendAsync<GroupAnchors>(HttpMethod.Get, $"troupes/{troupeId}/anchors", null, Speaking.AsTheCharacter, cancellation);

    public Task<AnchorView> SetDownAnchorAsync(Guid troupeId, string name, AnchorGround ground, AnchorFootprint footprint, string visibility, CancellationToken cancellation) =>
        SendAsync<AnchorView>(HttpMethod.Post, $"troupes/{troupeId}/anchors", SettingDown(name, ground, footprint, visibility), Speaking.AsTheCharacter, cancellation);

    // One of the player's own, held by their personal group, which Lantern makes if they have none yet.
    public Task<AnchorView> SetDownPersonalAnchorAsync(string name, AnchorGround ground, AnchorFootprint footprint, string visibility, CancellationToken cancellation) =>
        SendAsync<AnchorView>(HttpMethod.Post, "anchors/personal", SettingDown(name, ground, footprint, visibility), Speaking.AsTheCharacter, cancellation);

    private static object SettingDown(string name, AnchorGround ground, AnchorFootprint footprint, string visibility) =>
        new
        {
            name,
            worldId = ground.WorldId,
            territoryType = ground.TerritoryType,
            territoryUse = ground.TerritoryUse,
            instance = ground.Instance,
            anchor = ground.Anchor,
            shape = AnchorView.NameOf(footprint.Shape),
            size = AnchorView.NameOf(footprint.Size),
            rotation = footprint.Rotation,
            visibility,
        };

    public Task<AnchorView> MoveAnchorAsync(Guid anchorId, AnchorGround ground, CancellationToken cancellation) =>
        SendAsync<AnchorView>(HttpMethod.Put, $"anchors/{anchorId}/place", ground, Speaking.AsTheCharacter, cancellation);

    public Task<AnchorView> TurnAnchorAsync(Guid anchorId, int rotation, CancellationToken cancellation) =>
        SendAsync<AnchorView>(HttpMethod.Put, $"anchors/{anchorId}/turn", new { rotation }, Speaking.AsTheCharacter, cancellation);

    public Task<AnchorView> ReshapeAnchorAsync(Guid anchorId, AnchorShape shape, AnchorSize size, CancellationToken cancellation) =>
        SendAsync<AnchorView>(HttpMethod.Put, $"anchors/{anchorId}/footprint", new { shape = AnchorView.NameOf(shape), size = AnchorView.NameOf(size) }, Speaking.AsTheCharacter, cancellation);

    public Task<AnchorView> ShowAnchorToAsync(Guid anchorId, string visibility, CancellationToken cancellation) =>
        SendAsync<AnchorView>(HttpMethod.Put, $"anchors/{anchorId}/visibility", new { visibility }, Speaking.AsTheCharacter, cancellation);

    public Task<AnchorView> RenewAnchorAsync(Guid anchorId, CancellationToken cancellation) =>
        SendAsync<AnchorView>(HttpMethod.Post, $"anchors/{anchorId}/renew", null, Speaking.AsTheCharacter, cancellation);

    public Task RemoveAnchorAsync(Guid anchorId, CancellationToken cancellation) => RemoveAsync($"anchors/{anchorId}", cancellation);

    public Task<IReadOnlyList<AnchorSighting>> LookUpAnchorsAsync(string hash, CancellationToken cancellation) =>
        SendAsync<IReadOnlyList<AnchorSighting>>(HttpMethod.Post, "anchors/lookup", new { hash }, Speaking.AsTheCharacter, cancellation);

    // The cells that hold an anchor this player may see, as fingerprints like the public venue list's. Null when the list held is current.
    public Task<PublicVenueList?> FetchAnchorCellsAsync(string? heldVersion, CancellationToken cancellation) =>
        FetchFingerprintsAsync("anchors/cells", "anchor cells", heldVersion, cancellation);

    // Null when the list already held, named by its version, is still the current one.
    public Task<PublicVenueList?> FetchPublicVenuesAsync(string? heldVersion, CancellationToken cancellation) =>
        FetchFingerprintsAsync("venues/public", "public venues", heldVersion, cancellation);

    private async Task<PublicVenueList?> FetchFingerprintsAsync(string path, string what, string? heldVersion, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Get, path, () => null, Speaking.AsTheCharacter, cancellation, heldVersion);
        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                throw new NotLinkedException();
            case HttpStatusCode.NotModified:
                return null;
        }

        await ThrowIfRefusedAsync(response, cancellation);
        var version = response.Headers.TryGetValues("ETag", out var versions) ? versions.FirstOrDefault() : null;
        return PublicVenueList.Parse(await response.Content.ReadAsStringAsync(cancellation), version)
            ?? throw new LanternException($"Lantern sent a list of {what} that couldn't be read.");
    }

    public async Task<byte[]> FetchPictureAsync(Guid venueId, string digest, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Get, $"venues/{venueId}/images/{digest}", () => null, Speaking.AsTheCharacter, cancellation);
        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    public async Task<IReadOnlyList<string>> RefusedPicturesAsync(CancellationToken cancellation) =>
        (await SendAsync<RefusedPictures>(HttpMethod.Get, "images/refused", null, Speaking.AsTheCharacter, cancellation)).Digests;

    public Task<PictureLibrary> ListPicturesAsync(Guid troupeId, CancellationToken cancellation) =>
        SendAsync<PictureLibrary>(HttpMethod.Get, $"troupes/{troupeId}/images", null, Speaking.AsTheCharacter, cancellation);

    // The uploader has said the file is theirs, or theirs to use. Lantern keeps only what it rebuilds from it.
    public Task<UploadedAsset> UploadPictureAsync(Guid troupeId, string name, byte[] file, CancellationToken cancellation) =>
        UploadAsync($"troupes/{troupeId}/images", name, file, cancellation);

    public Task RemovePictureAsync(Guid troupeId, string digest, CancellationToken cancellation) =>
        RemoveAsync($"troupes/{troupeId}/images/{Uri.EscapeDataString(digest)}", cancellation);

    public async Task<byte[]> FetchModelAsync(Guid venueId, string digest, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Get, $"venues/{venueId}/models/{digest}", () => null, Speaking.AsTheCharacter, cancellation);
        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    public async Task<IReadOnlyList<string>> RefusedModelsAsync(CancellationToken cancellation) =>
        (await SendAsync<RefusedPictures>(HttpMethod.Get, "models/refused", null, Speaking.AsTheCharacter, cancellation)).Digests;

    // A picture from the workshop, any version of it, wherever a scene places it.
    public Task<byte[]> FetchWorkshopPictureAsync(string digest, CancellationToken cancellation) =>
        FetchBytesAsync($"workshop/assets/pictures/{Uri.EscapeDataString(digest)}", cancellation);

    public Task<byte[]> FetchWorkshopModelAsync(string digest, CancellationToken cancellation) =>
        FetchBytesAsync($"workshop/assets/models/{Uri.EscapeDataString(digest)}", cancellation);

    // The items behind digests a scene places, with every version of each. Digests no shared item has had are left out, and so
    // are adult items unless the account is an adult who asked to see them.
    public async Task<IReadOnlyList<WorkshopItem>> NewestAsync(IReadOnlyCollection<string> digests, CancellationToken cancellation) =>
        (await SendAsync<WorkshopItems>(HttpMethod.Post, "workshop/newest", new { digests }, Speaking.AsTheCharacter, cancellation)).Items;

    // Adult items are left out by Lantern unless the account is an adult who asked to see them.
    public Task<WorkshopItems> MyShelfAsync(CancellationToken cancellation) =>
        SendAsync<WorkshopItems>(HttpMethod.Get, "me/shelf", null, Speaking.AsTheCharacter, cancellation);

    public Task<WorkshopItems> GroupShelfAsync(Guid troupeId, CancellationToken cancellation) =>
        SendAsync<WorkshopItems>(HttpMethod.Get, $"troupes/{troupeId}/shelf", null, Speaking.AsTheCharacter, cancellation);

    // Adult items stay hidden unless the account is an adult who asked to see them.
    public Task<WorkshopFound> BrowseAsync(WorkshopQuery query, CancellationToken cancellation) =>
        SendAsync<WorkshopFound>(HttpMethod.Get, query.Address(), null, Speaking.AsTheCharacter, cancellation);

    // A picture or model kept at hand, offered in Pictures and Models on any stage. Anyone keeps their own shelf. Only a
    // group's owner and projectionists change the group's.
    public Task SaveToMyShelfAsync(Guid itemId, CancellationToken cancellation) =>
        SendWithoutAnswerAsync(HttpMethod.Put, $"me/shelf/{itemId}", cancellation);

    public Task RemoveFromMyShelfAsync(Guid itemId, CancellationToken cancellation) =>
        SendWithoutAnswerAsync(HttpMethod.Delete, $"me/shelf/{itemId}", cancellation);

    public Task SaveToGroupShelfAsync(Guid troupeId, Guid itemId, CancellationToken cancellation) =>
        SendWithoutAnswerAsync(HttpMethod.Put, $"troupes/{troupeId}/shelf/{itemId}", cancellation);

    public Task RemoveFromGroupShelfAsync(Guid troupeId, Guid itemId, CancellationToken cancellation) =>
        SendWithoutAnswerAsync(HttpMethod.Delete, $"troupes/{troupeId}/shelf/{itemId}", cancellation);

    // A picture's current version, or the picture that paints a model, as a PNG.
    public async Task<byte[]> FetchWorkshopPreviewAsync(Guid itemId, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Get, $"workshop/items/{itemId}/picture", () => null, Speaking.AsTheCharacter, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    // Whether the workshop shows the account adult content. Lantern refuses to show it to anyone not confirmed as an adult.
    public async Task ShowAdultAsync(bool shows, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Put, "me/shows-adult", () => JsonContent.Create(new { shows }, options: Wire), Speaking.ForTheAccount, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
    }

    public async Task<byte[]> FetchLayoutAsync(Guid itemId, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Get, $"workshop/items/{itemId}/layout", () => null, Speaking.AsTheCharacter, cancellation);
        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    public async Task<Guid> ShareLayoutAsync(string kind, string name, string description, IReadOnlyList<string> tags, byte[] document, CancellationToken cancellation)
    {
        var path = $"workshop/{kind}s?rights=true&name={Uri.EscapeDataString(name)}&description={Uri.EscapeDataString(description)}&tags={Uri.EscapeDataString(string.Join(',', tags))}";
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Post, path, () => new ByteArrayContent(document), Speaking.AsTheCharacter, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        var shared = await response.Content.ReadFromJsonAsync<WorkshopShared>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent an empty reply.");
        return shared.Id;
    }

    public Task<ModelLibrary> ListModelsAsync(Guid troupeId, CancellationToken cancellation) =>
        SendAsync<ModelLibrary>(HttpMethod.Get, $"troupes/{troupeId}/models", null, Speaking.AsTheCharacter, cancellation);

    // A .glb file. Lantern keeps only the shape it reads from it, and the picture it was painted with beside the group's pictures.
    public Task<UploadedAsset> UploadModelAsync(Guid troupeId, string name, byte[] file, CancellationToken cancellation) =>
        UploadAsync($"troupes/{troupeId}/models", name, file, cancellation);

    public Task RemoveModelAsync(Guid troupeId, string digest, CancellationToken cancellation) =>
        RemoveAsync($"troupes/{troupeId}/models/{Uri.EscapeDataString(digest)}", cancellation);

    // Asked without a token, so a plugin that has not linked yet still hears of maintenance and outages.
    public async Task<IReadOnlyList<Announcement>> FetchAnnouncementsAsync(CancellationToken cancellation)
    {
        using var response = await http.GetAsync("v1/api/announcements?for=plugin", cancellation);
        await ThrowIfRefusedAsync(response, cancellation);
        var answer = await response.Content.ReadFromJsonAsync<AnnouncementsOnTheWire>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent announcements that couldn't be read.");
        return answer.Announcements.Select(announcement => announcement.Read(now())).ToList();
    }

    // Vouches that the game says this character owns these houses.
    public async Task<IReadOnlyList<AttestedEstate>> AttestEstatesAsync(IReadOnlyList<OwnedEstate> owned, CancellationToken cancellation)
    {
        var estates = owned.Select(estate => new { estate.House, Kind = estate.KindOnTheWire });
        return (await SendAsync<Attestations>(HttpMethod.Post, "claims", new { estates }, Speaking.AsTheCharacter, cancellation)).Estates;
    }

    public async Task<TableauAnswer> FetchTableauAsync(Guid venueId, string stage, long? have, CancellationToken cancellation)
    {
        var path = $"venues/{venueId}/tableaux/{stage}" + (have is { } revision ? $"?have={revision}" : string.Empty);
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Get, path, () => null, Speaking.AsTheCharacter, cancellation);
        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                throw new NotLinkedException();
            case HttpStatusCode.NotModified:
                return TableauAnswer.Unchanged;
            case HttpStatusCode.NotFound:
                return TableauAnswer.NothingPublished;
        }

        await ThrowIfRefusedAsync(response, cancellation);
        var published = response.Headers.TryGetValues(RevisionHeader, out var values) && long.TryParse(values.FirstOrDefault(), out var number)
            ? number
            : throw new LanternException("Lantern sent a scene without its revision number.");
        return new TableauAnswer(TableauNews.Published, published, await response.Content.ReadAsByteArrayAsync(cancellation));
    }

    public async Task<long> PublishTableauAsync(Guid venueId, string stage, long basedOn, byte[] document, CancellationToken cancellation)
    {
        var path = $"venues/{venueId}/tableaux/{stage}?based_on={basedOn}";
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Put, path, () => new ByteArrayContent(document), Speaking.AsTheCharacter, cancellation);
        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                throw new NotLinkedException();
            case HttpStatusCode.Conflict:
                throw new StaleTableauException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        var published = await response.Content.ReadFromJsonAsync<Published>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent an empty reply.");
        return published.Revision;
    }

    // The category is one Lantern knows: harassment, hateful, adult_content, flashing, impersonation or other.
    public async Task ReportVenueAsync(Guid venueId, string category, string? remarks, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Post, $"venues/{venueId}/report", () => JsonContent.Create(new { category, remarks }, options: Wire), Speaking.AsTheCharacter, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
    }

    public async Task ReportWhatIsShownAsync(Guid venueId, ClientReport report, CancellationToken cancellation)
    {
        var body = new { report.Stage, report.PluginVersion, report.GameVersion, report.Joined, report.Capabilities, report.Skipped };
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Post, $"venues/{venueId}/client-report", () => JsonContent.Create(body, options: Wire), Speaking.AsTheCharacter, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
    }

    private async Task<UploadedAsset> UploadAsync(string library, string name, byte[] file, CancellationToken cancellation)
    {
        var path = $"{library}?rights=true&name={Uri.EscapeDataString(name)}";
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Post, path, () => new ByteArrayContent(file), Speaking.AsTheCharacter, cancellation, by: uploads);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadFromJsonAsync<UploadedAsset>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent an empty reply.");
    }

    private Task RemoveAsync(string path, CancellationToken cancellation) => SendWithoutAnswerAsync(HttpMethod.Delete, path, cancellation);

    private async Task<byte[]> FetchBytesAsync(string path, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(HttpMethod.Get, path, () => null, Speaking.AsTheCharacter, cancellation);
        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    private async Task SendWithoutAnswerAsync(HttpMethod method, string path, CancellationToken cancellation, object? body = null)
    {
        using var response = await SendWithACurrentTokenAsync(method, path, () => body is null ? null : JsonContent.Create(body, options: Wire), Speaking.AsTheCharacter, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, Speaking speaking, CancellationToken cancellation)
    {
        using var response = await SendWithACurrentTokenAsync(method, path, () => body is null ? null : JsonContent.Create(body, options: Wire), speaking, cancellation);
        if (speaking != Speaking.Unsigned && response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        return await response.Content.ReadFromJsonAsync<T>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent an empty reply.");
    }

    // A token Lantern no longer accepts, after a restart for instance, is replaced once before the link is given up as lost.
    private async Task<HttpResponseMessage> SendWithACurrentTokenAsync(HttpMethod method, string path, Func<HttpContent?> body, Speaking speaking, CancellationToken cancellation, string? unlessStill = null, HttpClient? by = null)
    {
        var mayHoldAStaleToken = HeldFor(speaking)?.Value is not null;
        var response = await SendOnceAsync(method, path, body, speaking, cancellation, unlessStill, by ?? http);
        if (!mayHoldAStaleToken || response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        response.Dispose();
        HeldFor(speaking)!.Value = null;
        return await SendOnceAsync(method, path, body, speaking, cancellation, unlessStill, by ?? http);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(HttpMethod method, string path, Func<HttpContent?> body, Speaking speaking, CancellationToken cancellation, string? unlessStill, HttpClient by)
    {
        using var request = new HttpRequestMessage(method, $"v1/api/{path}") { Content = body() };
        if (unlessStill is not null)
        {
            request.Headers.TryAddWithoutValidation("If-None-Match", unlessStill);
        }

        if (HeldFor(speaking) is { } held)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await CurrentTokenAsync(held, cancellation));
        }

        return await by.SendAsync(request, cancellation);
    }

    public Task<string> CurrentAccessTokenAsync(CancellationToken cancellation) => CurrentTokenAsync(characterToken, cancellation);

    private HeldToken? HeldFor(Speaking speaking) => speaking switch
    {
        Speaking.ForTheAccount => accountToken,
        Speaking.AsTheCharacter => characterToken,
        _ => null,
    };

    private async Task<string> CurrentTokenAsync(HeldToken held, CancellationToken cancellation)
    {
        if (held.Value is not null && now() < held.Expires - RenewalMargin)
        {
            return held.Value;
        }

        if (RefreshSecret is not { } refreshSecret)
        {
            throw new NotLinkedException();
        }

        var character = held == characterToken ? Character ?? throw new CharacterNotAddedException() : null;
        var gameAccount = character is null ? null : GameAccount;
        using var response = await http.PostAsJsonAsync("v1/api/devices/token", new { refreshSecret, character, gameAccount }, Wire, cancellation);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new NotLinkedException();
        }

        if (response.StatusCode == HttpStatusCode.Forbidden && character is not null)
        {
            throw new CharacterNotAddedException();
        }

        await ThrowIfRefusedAsync(response, cancellation);
        var granted = await response.Content.ReadFromJsonAsync<AccessGranted>(Wire, cancellation)
            ?? throw new LanternException("Lantern sent an empty reply.");
        held.Expires = now() + TimeSpan.FromSeconds(granted.ExpiresInSeconds);
        return held.Value = granted.AccessToken;
    }

    private static async Task ThrowIfRefusedAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        var reason = await ReadRefusalAsync(response, cancellation);
        throw new LanternException(reason ?? $"Lantern replied with error {(int)response.StatusCode}.");
    }

    private static async Task<string?> ReadRefusalAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<Refusal>(Wire, cancellation))?.Error;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
