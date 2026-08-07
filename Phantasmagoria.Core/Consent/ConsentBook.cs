using System.Collections.Immutable;
using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Consent;

public enum Joining
{
    Ask,
    Always,
    Never,
}

// The player's standing choices. They are kept on this computer and never sent to Lantern.
public sealed record ConsentBook(Grants Grants, ImmutableDictionary<Guid, Joining> Troupes)
{
    public static readonly ConsentBook Empty = new(Grants.Everything, ImmutableDictionary<Guid, Joining>.Empty);

    public Joining JoiningOf(Guid troupeId, bool isOwnedByThePlayer) =>
        Troupes.TryGetValue(troupeId, out var chosen) ? chosen : isOwnedByThePlayer ? Joining.Always : Joining.Ask;

    public ConsentBook With(Guid troupeId, Joining joining) => this with { Troupes = Troupes.SetItem(troupeId, joining) };

    // A venue reached because it is open to the public is answered for by itself, not by its troupe.
    public ImmutableDictionary<Guid, Joining> Venues
    {
        get;
        init => field = value ?? ImmutableDictionary<Guid, Joining>.Empty;
    } = ImmutableDictionary<Guid, Joining>.Empty;

    public Joining PublicVenues { get; init; } = Joining.Ask;

    // Whether the server info bar names the venue here. The Playbill still asks before anything is shown.
    public bool InServerInfoBar { get; init; } = true;

    public Joining JoiningOf(SharedStage stage) => stage.Access == VenueAccess.Public
        ? Venues.TryGetValue(stage.VenueId, out var chosen) ? chosen : PublicVenues
        : JoiningOf(stage.TroupeId, stage.IsOwnedByThePlayer);

    public ConsentBook With(Visit visit, Joining joining) => visit.Access == VenueAccess.Public
        ? this with { Venues = Venues.SetItem(visit.ChoiceKey, joining) }
        : With(visit.ChoiceKey, joining);

    // A public venue asks once: having joined it, the player is not asked there again.
    public ConsentBook AfterJoining(Visit visit) =>
        visit.Access == VenueAccess.Public && !Venues.ContainsKey(visit.ChoiceKey) ? With(visit, Joining.Always) : this;
}
