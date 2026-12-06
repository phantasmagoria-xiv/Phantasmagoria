using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Core.Consent;

public enum Joining
{
    Ask,
    Always,
    Never,
}

// The player's standing choices, kept on this computer. Only the choices about groups, a pause and a group's own grants,
// go to Lantern, so they follow the player to their other devices.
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

    public ImmutableDictionary<Guid, GroupChoice> Groups
    {
        get;
        init => field = value ?? ImmutableDictionary<Guid, GroupChoice>.Empty;
    } = ImmutableDictionary<Guid, GroupChoice>.Empty;

    // Groups chosen about here and not yet sent to Lantern, sent once the device is linked.
    public ImmutableHashSet<Guid> UnsentGroups
    {
        get;
        init => field = value ?? ImmutableHashSet<Guid>.Empty;
    } = ImmutableHashSet<Guid>.Empty;

    public GroupChoice ChoiceAbout(Guid troupeId) => Groups.TryGetValue(troupeId, out var chosen) ? chosen : GroupChoice.Usual;

    public bool IsPaused(Guid troupeId) => ChoiceAbout(troupeId).Paused;

    // A group's own grants stand in for the usual ones. Adult content stays one choice for every group.
    public Grants GrantsFor(Guid troupeId) => ChoiceAbout(troupeId).Grants is { } own ? own with { Adult = Grants.Adult } : Grants;

    public ConsentBook With(Guid troupeId, GroupChoice choice) => this with
    {
        Groups = choice.IsUsual ? Groups.Remove(troupeId) : Groups.SetItem(troupeId, choice),
        UnsentGroups = UnsentGroups.Add(troupeId),
    };

    public ConsentBook WithGroupsFrom(IReadOnlyList<GroupChoiceOnLantern> onLantern) =>
        this with { Groups = GroupChoices.Reconciled(Groups, UnsentGroups, onLantern) };

    // Lantern has it. Unless the player has changed it again since, it no longer waits to be sent.
    public ConsentBook Sent(Guid troupeId, GroupChoice sent) =>
        UnsentGroups.Contains(troupeId) && ChoiceAbout(troupeId) == sent ? this with { UnsentGroups = UnsentGroups.Remove(troupeId) } : this;

    // Whether the server info bar names the venue here. The Playbill still asks before anything is shown.
    public bool InServerInfoBar { get; init; } = true;

    // The player's own cap on the flashes they are shown. Off unless they ask for it. The number is kept either way.
    public bool LimitsFlashing { get; init; }

    public int FlashesPerSecond
    {
        get;
        init => field = Math.Clamp(value, FlashLimit.Fewest, FlashLimit.Most);
    } = FlashLimit.Usual;

    [JsonIgnore]
    public FlashLimit FlashLimit => LimitsFlashing ? FlashLimit.Of(FlashesPerSecond) : FlashLimit.None;

    // Whether to be asked about public open-world stages at all. Asked, unless the player chooses never to be.
    public Joining PublicSites { get; init; } = Joining.Ask;

    // Whether a marker stands at the middle of each Projection Anchor nearby.
    public bool ShowsAnchorMarkers { get; init; } = true;

    // Whether the Studio draws the outline of the anchor underfoot.
    public bool ShowsAnchorOutlines { get; init; } = true;

    public Joining JoiningOf(SharedStage stage) => stage.Access == VenueAccess.Public
        ? stage.IsSite ? JoiningOfAPublicSite(stage)
            : Venues.TryGetValue(stage.VenueId, out var chosen) ? chosen
            : PublicVenues
        : JoiningOf(stage.TroupeId, stage.IsOwnedByThePlayer);

    // A public open-world stage stands where anyone walks, so it is never joined without asking. The player may refuse it,
    // every stage of its troupe, or every public stage.
    private Joining JoiningOfAPublicSite(SharedStage stage) =>
        Venues.GetValueOrDefault(stage.VenueId) == Joining.Never
        || Troupes.GetValueOrDefault(stage.TroupeId) == Joining.Never
        || PublicSites == Joining.Never
            ? Joining.Never
            : Joining.Ask;

    public ConsentBook With(Visit visit, Joining joining) => visit.Access == VenueAccess.Public
        ? this with { Venues = Venues.SetItem(visit.ChoiceKey, joining) }
        : With(visit.ChoiceKey, joining);

    // A public venue asks once: having joined it, the player is not asked there again. A public open-world stage asks on
    // every visit unless the player says otherwise, since it stands where anyone walks.
    public ConsentBook AfterJoining(Visit visit) =>
        visit.Access == VenueAccess.Public && !visit.IsSite && !Venues.ContainsKey(visit.ChoiceKey) ? With(visit, Joining.Always) : this;
}
