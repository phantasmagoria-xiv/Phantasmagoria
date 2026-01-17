namespace Phantasmagoria.Core.Lantern;

public sealed record CharacterName(string Name, string World);

public sealed record LinkStarted(string UserCode, string DeviceSecret, int ExpiresInSeconds, string? ApproveAt = null);

public sealed record AccountSummary(Guid Id, string Handle, string DisplayName);

public sealed record TroupeMembership(Guid TroupeId, string Name, string Role)
{
    public bool MayRegisterVenues => Role is "owner" or "projectionist";
}

public sealed record Me(AccountSummary Account, IReadOnlyList<TroupeMembership> Troupes);

public sealed record HouseAddress(int WorldId, int TerritoryType, int Ward, int Plot);

public sealed record VenueYard(float[] Anchor, float Radius);

public sealed record Venue(Guid Id, Guid TroupeId, string Name, HouseAddress House, VenueYard? Yard);

public sealed record VenueSighting(string Sighting, string TroupeName, Guid Id, Guid TroupeId, string Name, HouseAddress House, VenueYard? Yard)
{
    public bool IsInsideTheHouse => Sighting == "inside_the_house";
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

public sealed class StaleTableauException() : Exception("Someone published a newer version of this stage first.");

public sealed class LanternException(string message) : Exception(message);

public sealed class CharacterNotAddedException() : Exception("This character has not been added to your Lantern account.");

public sealed class NotLinkedException() : Exception("This plugin is not linked to a Lantern account.");
