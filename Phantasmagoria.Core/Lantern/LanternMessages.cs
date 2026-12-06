namespace Phantasmagoria.Core.Lantern;

public sealed record LinkStarted(string UserCode, string DeviceSecret, int ExpiresInSeconds, string? ApproveAt = null);

// A link not yet approved has no refresh secret. It waits for the Lodestone when the Discord account approving it is too new to vouch for a character.
public sealed record LinkClaim(string? RefreshSecret, bool WaitsForTheLodestone)
{
    public const string WhyTheLodestone =
        "Your Discord account is new, so Phantasmagoria asks for a Lodestone check before it trusts a character link. Verify a character on your profile on the Phantasmagoria website, then press Link there again.";

    public const string RanOutWaitingForTheLodestone =
        "The code ran out while Phantasmagoria waited for your Lodestone check. Once a character is verified on your profile on the website, link again.";
}

public sealed record AccountSummary(Guid Id, string Handle, string DisplayName, bool Verified = false);

// A personal troupe is someone's own house: its owner and the people they have paired with. A moderator edits as an
// editor does and looks after the group's people too.
public sealed record TroupeMembership(Guid TroupeId, string Name, string Role, bool Personal = false)
{
    public bool MayRegisterVenues => Role is "owner" or "moderator" or "projectionist";

    public bool IsOwnHouse => Personal && Role == "owner";
}

// Someone the account has asked to pair with. A handle nobody holds waits like any other, so the list never tells whether it exists.
public sealed record Pair(string Handle, string? DisplayName, string State, long SinceSecondsAgo)
{
    public bool IsPaired => State == "paired";

    public string Name => DisplayName ?? Handle;

    // As Lantern reads a typed handle: spaces dropped, letters in capitals.
    public static string Tidied(string typed) => string.Concat(typed.Where(letter => !char.IsWhiteSpace(letter))).ToUpperInvariant();

    public static bool LooksLikeAHandle(string tidied) =>
        tidied.Length == 10 && tidied.StartsWith("PHM-", StringComparison.Ordinal) && tidied[4..].All(char.IsAsciiLetterOrDigit);

    // Worded as the website words it.
    public static string Age(long seconds) => seconds switch
    {
        < 90 => "just now",
        < 5400 => $"{Rounded(seconds / 60.0)} minutes ago",
        < 129600 => $"{Rounded(seconds / 3600.0)} hours ago",
        _ => $"{Rounded(seconds / 86400.0)} days ago",
    };

    private static long Rounded(double value) => (long)Math.Round(value, MidpointRounding.AwayFromZero);
}

// Whether the Discord server's adult role or an operator has confirmed the person is an adult. Nobody else is taken for one.
public sealed record Adulthood(bool Adult = false, string? ConfirmedBy = null, bool ShowsAdult = false);

public sealed record Me(AccountSummary Account, IReadOnlyList<TroupeMembership> Troupes, Adulthood? Adulthood = null)
{
    public bool IsAdult => Adulthood?.Adult == true;
}

public sealed record GroupPicture(string Digest, string Name, int Width, int Height, int Frames = 1);

// Most is how many pictures the group may hold.
public sealed record PictureLibrary(IReadOnlyList<GroupPicture> Images, int Most = 40);

public sealed record RefusedPictures(IReadOnlyList<string> Digests);

// A group's own model. Picture is the one Lantern took from the upload to paint it, if it carried one.
public sealed record GroupModel(string Digest, string Name, int Triangles, int Frames = 1, string? Picture = null);

// Most is how many models the group may hold.
public sealed record ModelLibrary(IReadOnlyList<GroupModel> Models, int Most = 20);

// A picture or model as Lantern kept it. Lantern rebuilds what is sent, so the digest is not the sent file's. A model's
// Picture is the one it was painted with, which joins the group's pictures too.
public sealed record UploadedAsset(string Digest, string? Picture = null);

// A picture or model from the workshop, kept on a shelf or found behind a digest a scene places, with every version it has
// had. A model's Picture paints its current one.
public sealed record WorkshopItem(
    Guid Id,
    string Kind,
    string Name,
    bool Adult,
    string Current,
    IReadOnlyList<string> Versions,
    int? Width = null,
    int? Height = null,
    int Frames = 1,
    int? Triangles = null,
    string? Picture = null,
    int? Columns = null)
{
    public bool IsModel => Kind == "model";
}

// Most is how many a shelf may hold.
public sealed record WorkshopItems(IReadOnlyList<WorkshopItem> Items, int Most = 200);

// Anything shared in the workshop, as a search lists it: a picture or model has its size and the picture that paints it,
// a prefab or scene what it holds.
public sealed record WorkshopListing(
    Guid Id,
    string Kind,
    string Name,
    string Description,
    string Creator,
    bool Mine,
    IReadOnlyList<string> Tags,
    long Saves = 0,
    int? Furnishings = null,
    int? Lights = null,
    int? Effects = null,
    int? Zones = null,
    int? Cues = null,
    bool Adult = false,
    string Current = "",
    IReadOnlyList<string>? Versions = null,
    int? Width = null,
    int? Height = null,
    int Frames = 1,
    int? Columns = null,
    int? Triangles = null,
    string? Picture = null,
    long UpdatedSecondsAgo = 0)
{
    public bool IsLayout => Kind is WorkshopKinds.Prefab or WorkshopKinds.Scene;

    // A model uploaded without a picture has nothing to preview.
    public bool HasPicture => Kind == WorkshopKinds.Picture || (Kind == WorkshopKinds.Model && Picture is not null);
}

public sealed record WorkshopTag(string Tag, long Items);

// One page of a search. When the words find nothing, the closest names and tags come back instead, and none of the counts.
public sealed record WorkshopFound(
    IReadOnlyList<WorkshopListing> Items,
    bool More,
    long Total,
    bool AdultShown = false,
    bool CloseMatches = false,
    long Pictures = 0,
    long Models = 0,
    long Prefabs = 0,
    long Scenes = 0,
    IReadOnlyList<WorkshopTag>? Tags = null,
    string Sort = WorkshopSorts.Popular);

public sealed record WorkshopShared(Guid Id);

public sealed record HouseAddress(int WorldId, int TerritoryType, int Ward, int Plot);

public sealed record VenueYard(float[] Anchor, float Radius);

public sealed record Venue(Guid Id, Guid TroupeId, string Name, HouseAddress House, VenueYard? Yard);

// A house as its group's list shows it. It is public only while a host holds the claim on it and no operator holds it
// private. Claim is none, yours, a_hosts or someone_elses. The host holding it is named only to their own group.
public sealed record ListedVenue(Guid Id, Guid TroupeId, string Name, HouseAddress House, VenueYard? Yard, bool Public, bool HeldPrivate, string Claim = ListedVenue.NoClaim, string? ClaimHolder = null)
{
    public const string NoClaim = "none";
    public const string YourClaim = "yours";
    public const string AHostsClaim = "a_hosts";
}

// What the public directory says of a venue. It shows there only while the venue is public too.
public sealed record VenueListing(bool Listed = false, string Text = "", bool InTheDirectory = false);

public sealed record VenueHost(string Handle, string DisplayName, string Role);

// A venue described in full, house or anchor: an anchor keeps ward and plot at -1.
public sealed record VenueDetail(
    Guid Id,
    Guid TroupeId,
    string Name,
    HouseAddress House,
    VenueYard? Yard,
    bool Public,
    bool HeldPrivate,
    string TroupeName,
    bool Personal,
    string YourRole,
    VenueListing Listing,
    string Claim = ListedVenue.NoClaim,
    string? ClaimHolder = null,
    IReadOnlyList<VenueHost>? Hosts = null);

public sealed record VenueSighting(string Sighting, string TroupeName, Guid Id, Guid TroupeId, string Name, HouseAddress House, VenueYard? Yard, string? Access = null)
{
    public bool IsInsideTheHouse => Sighting == "inside_the_house";

    public bool IsOpenToThePublic => Access == "public";
}

// How the player comes to see a venue: as one of its troupe, or as anyone may because its host opened it.
public enum VenueAccess
{
    Member,
    Public,
}

public sealed record AttestedEstate(HouseAddress House, string Kind, string Outcome)
{
    public bool IsHeld => Outcome is "claimed" or "renewed";
}

public enum TableauNews
{
    Unchanged,
    NothingPublished,
    Published,
}

public sealed record TableauAnswer(TableauNews News, long Revision, byte[] Document)
{
    public static readonly TableauAnswer Unchanged = new(TableauNews.Unchanged, 0, []);
    public static readonly TableauAnswer NothingPublished = new(TableauNews.NothingPublished, 0, []);
}

public sealed class StaleTableauException() : Exception("Someone else published a newer version of this scene first.");

public sealed class LanternException(string message) : Exception(message);

public sealed class CharacterNotAddedException() : Exception("This character hasn't been added to your Lantern account.");

public sealed class NotLinkedException() : Exception("This device isn't linked to a Lantern account.");
