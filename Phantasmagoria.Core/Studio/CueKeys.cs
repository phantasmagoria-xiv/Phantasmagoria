using System.Collections.Immutable;

namespace Phantasmagoria.Core.Studio;

// A key, with the modifiers that must be held and no others. Keys are Windows virtual-key codes.
public readonly record struct KeyBinding(int Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    public string Label =>
        $"{(Ctrl ? "Ctrl+" : string.Empty)}{(Shift ? "Shift+" : string.Empty)}{(Alt ? "Alt+" : string.Empty)}{KeyNames.Of(Key)}";

    public bool IsHeldBy(bool ctrl, bool shift, bool alt) => Ctrl == ctrl && Shift == shift && Alt == alt;
}

public static class KeyNames
{
    private static readonly IReadOnlyDictionary<int, string> Named = new Dictionary<int, string>
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x20] = "Space",
        [0x21] = "Page Up", [0x22] = "Page Down", [0x23] = "End", [0x24] = "Home",
        [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2D] = "Insert", [0x2E] = "Delete",
        [0x6A] = "Num *", [0x6B] = "Num +", [0x6D] = "Num -", [0x6E] = "Num .", [0x6F] = "Num /",
        [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`",
        [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
    };

    public static string Of(int key) => key switch
    {
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)key).ToString(),
        >= 0x60 and <= 0x69 => $"Num {key - 0x60}",
        >= 0x70 and <= 0x87 => $"F{key - 0x6F}",
        _ => Named.GetValueOrDefault(key, $"Key {key}"),
    };

    // Modifiers are held with a key rather than bound alone, and Escape is how a binding is left as it was.
    public static bool CanBeBound(int key) => key is >= 0x08 and not (0x10 or 0x11 or 0x12 or 0x14 or 0x1B or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5));
}

// Which keys fire the first pads of the cue pad, and when they are listened for.
public sealed record CueKeys(bool Enabled, bool EvenWhenTheStudioIsNotFocused, ImmutableList<KeyBinding?> Pads)
{
    public const int PadsWithKeys = 10;

    public static readonly CueKeys Default = new(
        true,
        false,
        [.. Enumerable.Range(1, 9).Select(digit => (KeyBinding?)new KeyBinding(0x30 + digit)), new KeyBinding(0x30)]);

    public KeyBinding? For(int pad) => pad >= 0 && pad < Pads.Count ? Pads[pad] : null;

    public string? NameFor(int pad) => Enabled ? For(pad)?.Label : null;

    public int? PadWith(KeyBinding binding) => Pads.IndexOf(binding) is >= 0 and var pad ? pad : null;

    // A key fires one pad: binding it anew takes it from whichever pad had it.
    public CueKeys With(int pad, KeyBinding? binding)
    {
        if (pad < 0 || pad >= PadsWithKeys)
        {
            return this;
        }

        var pads = Sound().Pads.Select(held => held is { } other && other == binding ? null : held).ToImmutableList();
        return this with { Pads = pads.SetItem(pad, binding) };
    }

    public CueKeys Sound() => Pads is { Count: PadsWithKeys }
        ? this
        : this with { Pads = [.. (Pads ?? []).Take(PadsWithKeys), .. Enumerable.Repeat((KeyBinding?)null, Math.Max(0, PadsWithKeys - (Pads?.Count ?? 0)))] };
}

// Turns bound keys held into pads pressed once each. A key already down when listening starts gives nothing until pressed again.
public sealed class CueKeyListener
{
    private readonly HashSet<int> held = [];

    public IReadOnlyList<int> Heard(Func<int, bool> isDown, bool listening, CueKeys keys, bool ctrl, bool shift, bool alt)
    {
        List<int>? heard = null;
        var bound = keys.Pads.Select((binding, pad) => (binding, pad)).Where(entry => entry.binding is not null).ToList();
        held.RemoveWhere(key => !isDown(key));
        foreach (var (binding, pad) in bound)
        {
            var key = binding!.Value.Key;
            if (isDown(key) && !held.Contains(key) && listening && keys.Enabled && binding.Value.IsHeldBy(ctrl, shift, alt))
            {
                (heard ??= []).Add(pad);
            }
        }

        held.UnionWith(bound.Select(entry => entry.binding!.Value.Key).Where(isDown));
        return heard ?? (IReadOnlyList<int>)[];
    }
}
