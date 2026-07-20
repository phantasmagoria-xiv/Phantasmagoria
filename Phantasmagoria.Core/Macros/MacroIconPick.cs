using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Macros;

public enum MacroIconKind
{
    Macro,
    Action,
    PvpAction,
    BlueAction,
    GeneralAction,
    Emote,
    Item,
    Mount,
    Minion,
    Status,
    Numbered,
}

// The icon chosen for a macro. The game keeps an icon from its own macro list with the macro, shows anything it can
// name through a /micon line, and forgets every other icon the next time it loads the macros, which is why
// Phantasmagoria remembers those and sets them again.
public sealed record MacroIconPick(MacroIconKind Kind, uint Icon, string Name = "")
{
    public const string Command = "/micon";

    [JsonIgnore]
    public bool IsShownByName => Kind is not (MacroIconKind.Macro or MacroIconKind.Status or MacroIconKind.Numbered);

    [JsonIgnore]
    public bool IsKeptByTheGame => Kind is not (MacroIconKind.Status or MacroIconKind.Numbered);

    [JsonIgnore]
    public string? Line => !IsShownByName ? null : Word is { Length: > 0 } word ? $"{Command} \"{Name}\" {word}" : $"{Command} \"{Name}\"";

    [JsonIgnore]
    public bool IsSound => Enum.IsDefined(Kind) && Icon > 0 && Name is not null && (!IsShownByName || CanBeNamed(Name));

    [JsonIgnore]
    public string Described => Name.Length > 0 ? Name : Kind == MacroIconKind.Macro ? "A macro icon" : $"Icon {Icon}";

    public string? CautionWhen(bool iconsAreSetAgainAtLogin) => Kind switch
    {
        MacroIconKind.Item => "The game shows an item's icon only while you carry one of it.",
        MacroIconKind.Status or MacroIconKind.Numbered => iconsAreSetAgainAtLogin
            ? "Phantasmagoria sets this icon again each time you log in, as long as the macro stays the same."
            : "The game only keeps this icon until you log out. After that, the macro goes back to the plain macro icon.",
        _ => null,
    };

    public string KeptHow(bool iconsAreSetAgainAtLogin) =>
        IsShownByName ? "Shown by a /micon line"
        : IsKeptByTheGame ? "Kept with the macro"
        : iconsAreSetAgainAtLogin ? "Set again each time you log in"
        : "Kept until you log out";

    // What the macro itself is given: a named icon is shown by its line, over the usual icon for what the macro does.
    public uint Written(uint usual) => IsShownByName ? usual : Icon;

    // A name the game would take whole between quotes on one macro line.
    public static bool CanBeNamed(string name) =>
        name.Trim().Length > 0
        && name == name.Trim()
        && name.Length <= MacroLimits.LineLength - 40
        && !name.Any(letter => letter == '"' || char.IsControl(letter))
        && !CueCommand.IsRewrittenByMacros(name);

    private string Word => Kind switch
    {
        MacroIconKind.PvpAction => "pvpaction",
        MacroIconKind.BlueAction => "blueaction",
        MacroIconKind.GeneralAction => "general",
        MacroIconKind.Emote => "emote",
        MacroIconKind.Item => "item",
        MacroIconKind.Mount => "mount",
        MacroIconKind.Minion => "minion",
        _ => string.Empty,
    };
}
