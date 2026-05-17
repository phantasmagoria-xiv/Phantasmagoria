using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Macros;

// Everything one slot of the game's macro window holds.
public sealed record HeldMacro(string Name, IReadOnlyList<string> Lines, uint Icon)
{
    public string Text => string.Join('\n', Lines.Take(LastWrittenLine + 1));

    // What the player is shown of it when choosing a slot.
    public MacroSlot Shown => new(Name, Lines.FirstOrDefault(line => !string.IsNullOrEmpty(line)) ?? string.Empty);

    // The same name and every line the same: nothing about the macro has been changed, whatever its icon.
    public bool SaysWhat(HeldMacro other) => Name == other.Name && Lines.SequenceEqual(other.Lines);

    private int LastWrittenLine
    {
        get
        {
            var last = Lines.Count - 1;
            while (last >= 0 && string.IsNullOrEmpty(Lines[last]))
            {
                last--;
            }

            return last;
        }
    }
}

public enum IconFate
{
    StillShown,
    ToSetAgain,
    NoLongerOurs,
}

// A macro Phantasmagoria wrote under an icon the game does not keep: where it is, what was written, and the icon.
// An individual macro belongs to the character who made it. A shared macro belongs to every character played on this
// computer, as the game's shared macros and these records both do, so whoever is playing looks after it.
public sealed record RememberedIcon(ulong Character, bool IsShared, int Slot, string Name, string Text, uint Icon, string IconName = "")
{
    [JsonIgnore]
    public bool IsSound => Slot is >= 0 and < MacroLimits.Slots && Icon > 0 && Name is { Length: > 0 } && Text is { Length: > 0 } && IconName is not null && (IsShared || Character != 0);

    [JsonIgnore]
    public string Place => $"{(IsShared ? "Shared" : "Individual")} No. {Slot:00}";

    public static RememberedIcon Of(ulong character, bool isShared, int slot, ShowMacro macro, MacroIconPick icon) =>
        new(character, isShared, slot, macro.Name, macro.Text, icon.Icon, icon.Described);

    public bool IsLookedAfterBy(ulong character) => character != 0 && (IsShared || Character == character);

    public bool IsWhere(RememberedIcon other) => IsShared == other.IsShared && Slot == other.Slot && (IsShared || Character == other.Character);

    // The macro is ours only while its name and every line are exactly what was written.
    public bool IsStill(HeldMacro held) => held.Name == Name && held.Text == Text;

    // An icon the player has since chosen in the game's own window is theirs to keep.
    public IconFate FateOf(HeldMacro held, bool iconWasChosenInTheGame) =>
        !IsStill(held) ? IconFate.NoLongerOurs
        : held.Icon == Icon ? IconFate.StillShown
        : iconWasChosenInTheGame ? IconFate.NoLongerOurs
        : IconFate.ToSetAgain;
}

public sealed record RememberedIcons(bool SetAgainAtLogin = true, ImmutableList<RememberedIcon>? Macros = null)
{
    [JsonIgnore]
    public ImmutableList<RememberedIcon> Sound =>
        Macros is null ? [] : [.. Macros.Where(macro => macro is { IsSound: true }).Reverse().DistinctBy(macro => (macro.IsShared, macro.Slot, macro.IsShared ? 0 : macro.Character)).Reverse()];

    public IEnumerable<RememberedIcon> LookedAfterBy(ulong character) => Sound.Where(macro => macro.IsLookedAfterBy(character));

    public RememberedIcons Remembering(RememberedIcon macro) =>
        macro.IsSound ? this with { Macros = Sound.RemoveAll(macro.IsWhere).Add(macro) } : this with { Macros = Sound };

    public RememberedIcons Forgetting(RememberedIcon macro) => this with { Macros = Sound.RemoveAll(macro.IsWhere) };

    public RememberedIcons ForgettingAll() => this with { Macros = [] };

    // What the dialog wrote takes the slot: an icon the game keeps needs no looking after.
    public RememberedIcons AfterWriting(ulong character, bool isShared, int slot, ShowMacro macro, MacroIconPick icon)
    {
        var written = RememberedIcon.Of(character, isShared, slot, macro, icon);
        return icon.IsKeptByTheGame ? Forgetting(written) : Remembering(written);
    }
}

// How long the icons are looked at after a login, or after the game's User Macros window closes.
public static class IconWatch
{
    public const long LookEveryMs = 250;
    public const long AtLeastMs = 2_000;
    public const long GiveUpAfterMs = 60_000;

    // A slot that reads differently is believed only once the game has held this character's macros this long:
    // straight after a login the slot can still read as it did before the macros were loaded.
    public const long BelieveAChangeAfterMs = 10_000;

    public static bool HasGivenUp(long startedAt, long now) => now - startedAt > GiveUpAfterMs;

    public static bool BelievesAChange(long? macrosHeldSince, long now) => macrosHeldSince is { } since && now - since >= BelieveAChangeAfterMs;

    public static bool HasLookedLongEnough(long startedAt, long? macrosHeldSince, long now) => now - startedAt >= AtLeastMs && BelievesAChange(macrosHeldSince, now);
}
