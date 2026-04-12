using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

internal sealed class KeysPage(StudioLayoutStore layouts, CueHotkeys hotkeys, CueDeck deck) : ISettingsPage
{
    private const int FirstKey = 0x08;
    private const int LastKey = 0xFE;
    private const int Escape = 0x1B;

    private int? waitingFor;
    private HashSet<int> downWhenAsked = [];

    public string Title => "Keys";

    public void Draw()
    {
        var keys = layouts.Layout.KeysForCues;
        Kit.Heading("Cue pad");
        Kit.MutedWrapped("Each of the first ten pads can have a key, alone or with Ctrl, Shift or Alt. Keys are never heard while you are typing.");

        var enabled = keys.Enabled;
        if (ImGui.Checkbox("Keys fire cues", ref enabled))
        {
            Change(held => held with { Enabled = enabled });
        }

        var everywhere = keys.EvenWhenTheStudioIsNotFocused;
        if (ImGui.Checkbox("Also when the studio is not in front", ref everywhere))
        {
            Change(held => held with { EvenWhenTheStudioIsNotFocused = everywhere });
        }

        Kit.Tip("Off: keys fire cues only while the studio window has focus. On: they fire whenever you are a host at a stage, with the studio open or closed.");
        Kit.Notice(
            FontAwesomeIcon.InfoCircle,
            "The game hears these keys too, so a key bound here still presses whatever it does in the game. Choose keys the game leaves free, or put a cue on a hotbar with a macro: /phantasm cue <name>",
            Palette.Muted);
        ImGui.Spacing();

        HearTheKeyWaitedFor();
        var cues = deck.Cues;
        for (var pad = 0; pad < CueKeys.PadsWithKeys; pad++)
        {
            DrawPad(pad, keys, pad < cues.Count ? cues[pad].Label : null);
        }

        ImGui.Spacing();
        if (Kit.Button("Back to 1 to 0", "Give the ten pads the number keys again."))
        {
            StopWaiting();
            Change(held => held with { Pads = CueKeys.Default.Pads });
        }
    }

    private void DrawPad(int pad, CueKeys keys, string? cue)
    {
        using var id = Dalamud.Interface.Utility.Raii.ImRaii.PushId(pad);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"Pad {pad + 1}");
        ImGui.SameLine(Kit.Scaled(70f));
        var waiting = waitingFor == pad;
        var label = waiting ? "Press a key… (Esc leaves it)" : keys.For(pad)?.Label ?? "No key";
        if (ImGui.Button(label, new System.Numerics.Vector2(Kit.Scaled(210f), 0f)))
        {
            if (waiting)
            {
                StopWaiting();
            }
            else
            {
                (waitingFor, downWhenAsked, hotkeys.IsPaused) = (pad, [.. AllKeys().Where(hotkeys.IsDown)], true);
            }
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Times, "Take the key from this pad.", whyNot: keys.For(pad) is null ? "This pad has no key." : null))
        {
            StopWaiting();
            Change(held => held.With(pad, null));
        }

        ImGui.SameLine();
        Kit.Muted(cue ?? "no cue here yet");
    }

    private void HearTheKeyWaitedFor()
    {
        if (waitingFor is not { } pad)
        {
            return;
        }

        if (hotkeys.IsDown(Escape))
        {
            StopWaiting();
            return;
        }

        downWhenAsked.RemoveWhere(key => !hotkeys.IsDown(key));
        var pressed = AllKeys().Where(key => KeyNames.CanBeBound(key) && hotkeys.IsDown(key) && !downWhenAsked.Contains(key)).Cast<int?>().FirstOrDefault();
        if (pressed is { } key)
        {
            var io = ImGui.GetIO();
            Change(held => held.With(pad, new KeyBinding(key, io.KeyCtrl, io.KeyShift, io.KeyAlt)));
            StopWaiting();
        }
    }

    private void StopWaiting() => (waitingFor, hotkeys.IsPaused) = (null, false);

    private void Change(Func<CueKeys, CueKeys> change)
    {
        layouts.Change(layout => layout with { CueKeys = change(layout.KeysForCues) });
        layouts.PersistChanges();
    }

    private static IEnumerable<int> AllKeys() => Enumerable.Range(FirstKey, LastKey - FirstKey + 1);
}
