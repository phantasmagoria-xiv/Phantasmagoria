using System.Collections.Immutable;

namespace Phantasmagoria.Core.Consent;

// What the player chose about one group: paused, so nothing of its shows anywhere until they resume, and which kinds of
// change they take from it. No grants of its own means the player's usual ones.
public sealed record GroupChoice(bool Paused = false, Grants? Grants = null)
{
    public static readonly GroupChoice Usual = new();

    public bool IsUsual => !Paused && Grants is null;
}

// A group choice as Lantern keeps it for the account, so it follows the player to every device.
public sealed record GroupChoiceOnLantern(Guid TroupeId, bool Paused, IReadOnlyList<string>? Grants);

public static class GroupChoices
{
    private static readonly IReadOnlyList<(SceneKind Kind, string Name)> Names =
    [
        (SceneKind.Environment, "environment"),
        (SceneKind.TimeAndWeather, "time_and_weather"),
        (SceneKind.Furnishings, "furnishings"),
        (SceneKind.Lights, "lights"),
        (SceneKind.Effects, "effects"),
        (SceneKind.Blocking, "blocking"),
        (SceneKind.Pictures, "pictures"),
        (SceneKind.Models, "models"),
        (SceneKind.Text, "text"),
        (SceneKind.Flashing, "flashing"),
    ];

    private static readonly Grants Nothing = new(false, false, false, false, false, false, false, false, false, false, false);

    // Adult content is never a group's to grant: it is the player's choice for every group at once.
    public static IReadOnlyList<string> NamesOf(Grants grants) => [.. Names.Where(named => grants.Allows(named.Kind)).Select(named => named.Name)];

    // A kind this plugin doesn't know is passed over, so a newer device's choices don't break an older one.
    public static Grants GrantsOf(IEnumerable<string> names)
    {
        var granted = names.ToHashSet(StringComparer.Ordinal);
        return Names.Aggregate(Nothing, (grants, named) => grants.With(named.Kind, granted.Contains(named.Name)));
    }

    public static GroupChoiceOnLantern ToLantern(Guid troupeId, GroupChoice choice) =>
        new(troupeId, choice.Paused, choice.Grants is { } grants ? NamesOf(grants) : null);

    public static GroupChoice FromLantern(GroupChoiceOnLantern held) =>
        new(held.Paused, held.Grants is { } names ? GrantsOf(names) : null);

    // What Lantern holds stands, except for groups changed here and not yet sent: those keep what was chosen here,
    // to be sent next. A group Lantern no longer lists went back to the usual on another device.
    public static ImmutableDictionary<Guid, GroupChoice> Reconciled(
        ImmutableDictionary<Guid, GroupChoice> here,
        IReadOnlySet<Guid> unsent,
        IReadOnlyList<GroupChoiceOnLantern> onLantern)
    {
        var fromLantern = onLantern.Where(held => !unsent.Contains(held.TroupeId)).Select(held => KeyValuePair.Create(held.TroupeId, FromLantern(held)));
        var keptHere = here.Where(chosen => unsent.Contains(chosen.Key));
        return ImmutableDictionary.CreateRange(fromLantern.Concat(keptHere).Where(chosen => !chosen.Value.IsUsual));
    }
}
