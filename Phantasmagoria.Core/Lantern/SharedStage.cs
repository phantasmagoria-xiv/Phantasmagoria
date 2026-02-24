using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Lantern;

// The stage the player stands on, seen as a room or the yard of a venue: one of their troupes', or one open to the public.
public sealed record SharedStage(
    string StageKey,
    Guid VenueId,
    string VenueName,
    string TroupeName,
    string StageName,
    bool MayPublish,
    Guid TroupeId = default,
    bool IsOwnedByThePlayer = false,
    VenueAccess Access = VenueAccess.Member)
{
    private const string Yard = "yard";

    public static SharedStage? Of(ActiveStage? active, IReadOnlyList<VenueSighting> here, Me? me)
    {
        if (active is not { } stage || me is null || NameOf(stage.Location) is not { } stageName)
        {
            return null;
        }

        var location = stage.Location;
        var house = new HouseAddress((int)location.WorldId, (int)location.TerritoryType, location.Ward, location.Plot);
        var venue = here.FirstOrDefault(sighting => sighting.House == house && (stageName == Yard || sighting.IsInsideTheHouse));
        if (venue is null)
        {
            return null;
        }

        var membership = me.Troupes.FirstOrDefault(troupe => troupe.TroupeId == venue.TroupeId);
        return new SharedStage(
            stage.Key,
            venue.Id,
            venue.Name,
            venue.TroupeName,
            stageName,
            membership is { MayRegisterVenues: true },
            venue.TroupeId,
            membership is { Role: "owner" },
            membership is null && venue.IsOpenToThePublic ? VenueAccess.Public : VenueAccess.Member);
    }

    private static string? NameOf(StageLocation location) => location.Kind switch
    {
        StageKind.Yard => Yard,
        StageKind.Interior when location.Room is >= 0 and <= ushort.MaxValue => $"room{location.Room}",
        _ => null,
    };
}
