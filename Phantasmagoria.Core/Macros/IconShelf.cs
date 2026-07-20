using System.Collections.Immutable;

namespace Phantasmagoria.Core.Macros;

public enum IconShelf
{
    Macro,
    Actions,
    GeneralActions,
    Emotes,
    Items,
    Mounts,
    Minions,
    StatusEffects,
    ByNumber,
}

// One icon on a shelf. Its group is what the shelf can be narrowed by: for an action, the job it belongs to.
public sealed record IconChoice(MacroIconPick Pick, string Group = "");

public static class IconShelves
{
    public const int RecentsKept = 12;

    public static readonly IReadOnlyList<IconShelf> All = Enum.GetValues<IconShelf>();

    public static string Title(IconShelf shelf) => shelf switch
    {
        IconShelf.Macro => "Macro icons",
        IconShelf.Actions => "Actions",
        IconShelf.GeneralActions => "General actions",
        IconShelf.Emotes => "Emotes",
        IconShelf.Items => "Items",
        IconShelf.Mounts => "Mounts",
        IconShelf.Minions => "Minions",
        IconShelf.StatusEffects => "Status effects",
        _ => "By number",
    };

    public static string About(IconShelf shelf, bool iconsAreSetAgainAtLogin = false) => shelf switch
    {
        IconShelf.Macro => "The icons the game's own macro window offers. The game keeps these with the macro.",
        IconShelf.Items => "Shown by a /micon line, the game's own way, and only while you carry one of the item.",
        IconShelf.StatusEffects or IconShelf.ByNumber => iconsAreSetAgainAtLogin
            ? "The game doesn't keep these with a macro, so Phantasmagoria sets them again each time you log in, as long as the macro stays the same."
            : "The game only keeps these until you log out. After that, the macro goes back to the plain macro icon.",
        _ => "Shown by a /micon line, the game's own way, so the icon stays with the macro.",
    };

    // The largest shelves list nothing until this many letters of a name are typed.
    public static int LettersBeforeListing(IconShelf shelf) => shelf == IconShelf.Items ? 2 : 0;

    public static bool IsNarrowedByGroup(IconShelf shelf) => shelf == IconShelf.Actions;

    public static bool Lists(IconShelf shelf, string search) => search.Trim().Length >= LettersBeforeListing(shelf);

    // Names in order, with one icon for each name the game would read the same way.
    public static ImmutableArray<IconChoice> Shelved(IEnumerable<IconChoice> choices) =>
    [
        .. choices
            .Where(choice => choice.Pick.IsSound)
            .DistinctBy(choice => (choice.Pick.Kind, choice.Pick.IsShownByName ? choice.Pick.Name.ToUpperInvariant() : $"{choice.Pick.Name}\n{choice.Pick.Icon}"))
            .OrderBy(choice => choice.Pick.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(choice => choice.Pick.Icon),
    ];

    public static ImmutableArray<string> Groups(IEnumerable<IconChoice> choices) =>
        [.. choices.Select(choice => choice.Group).Where(group => group.Length > 0).Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase)];

    // Those whose name holds the words typed, or whose number is the one typed, in the order they are shelved.
    public static IconChoice[] Find(IReadOnlyList<IconChoice> choices, string search, string group = "")
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var number = words.Length == 1 && uint.TryParse(words[0], out var typed) ? typed : 0;
        var found = new List<IconChoice>();
        foreach (var choice in choices)
        {
            if (group.Length > 0 && choice.Group != group)
            {
                continue;
            }

            if ((number > 0 && choice.Pick.Icon == number) || words.All(word => choice.Pick.Name.Contains(word, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add(choice);
            }
        }

        return [.. found];
    }

    public static ImmutableList<MacroIconPick> Remembering(ImmutableList<MacroIconPick>? recents, MacroIconPick pick) =>
        pick.IsSound ? [pick, .. SoundRecents(recents).Where(recent => recent != pick).Take(RecentsKept - 1)] : SoundRecents(recents);

    public static ImmutableList<MacroIconPick> SoundRecents(ImmutableList<MacroIconPick>? recents) =>
        recents is null ? [] : [.. recents.Where(recent => recent is { IsSound: true }).Distinct().Take(RecentsKept)];
}
