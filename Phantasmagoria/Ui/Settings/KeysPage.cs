using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

internal sealed class KeysPage(StudioLayoutStore layouts, CueHotkeys hotkeys, CueDeck deck, RememberedIconList macroIcons) : ISettingsPage
{
    private const int FirstKey = 0x08;
    private const int LastKey = 0xFE;
    private const int Escape = 0x1B;

    private int? waitingFor;
    private HashSet<int> downWhenAsked = [];
    private int lastDrawnInFrame = -2;
    private string? saidAboutTheLastKey;

    public string Title => "Keys";

    public void Draw()
    {
        StopWaitingIfThePageWasAway();
        var keys = layouts.Layout.KeysForCues;
        Kit.Heading("Cue pad");
        Kit.MutedWrapped("Each of the first ten pads can have a key, alone or with Ctrl, Shift or Alt. Keys do nothing while you are typing.");

        var enabled = keys.Enabled;
        if (ImGui.Checkbox("Keys fire cues", ref enabled))
        {
            Change(held => held with { Enabled = enabled });
        }

        var everywhere = keys.EvenWhenTheStudioIsNotFocused;
        if (ImGui.Checkbox("Also when the Studio is not focused", ref everywhere))
        {
            Change(held => held with { EvenWhenTheStudioIsNotFocused = everywhere });
        }

        Kit.Tip("Off: keys fire cues only while the Studio window has focus. On: they fire whenever you are in a place you host, with the Studio open or closed.");
        Kit.Notice(
            FontAwesomeIcon.InfoCircle,
            "The game also receives these keys, so a key set here still does whatever it does in the game. Choose keys the game leaves free, or put a cue on a hotbar with a macro: /phantasm cue <name>",
            Palette.Muted);
        ImGui.Spacing();

        HearTheKeyWaitedFor();
        // What the cues are called is for those who may edit them: a guest sees the pads and their keys only.
        var cues = deck.CanEdit ? deck.Cues : null;
        for (var pad = 0; pad < CueKeys.PadsWithKeys; pad++)
        {
            DrawPad(pad, keys, cues is null ? null : pad < cues.Count ? cues[pad].Label : "no cue");
        }

        if (saidAboutTheLastKey is { } said)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, said, Palette.Caution);
        }

        ImGui.Spacing();
        if (Kit.Button("Reset to 1-0", "Give the ten pads the number keys 1 to 0 again."))
        {
            StopWaiting();
            saidAboutTheLastKey = null;
            Change(held => held with { Pads = CueKeys.Default.Pads });
        }

        ImGui.Spacing();
        macroIcons.Draw();
    }

    private void DrawPad(int pad, CueKeys keys, string? cue)
    {
        using var id = Dalamud.Interface.Utility.Raii.ImRaii.PushId(pad);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted($"Pad {pad + 1}");
        ImGui.SameLine(Kit.Scaled(70f));
        var waiting = waitingFor == pad;
        var label = waiting ? "Press a key… (Esc cancels)" : keys.For(pad)?.Label ?? "No key";
        if (ImGui.Button(label, new System.Numerics.Vector2(Kit.Scaled(210f), 0f)))
        {
            if (waiting)
            {
                StopWaiting();
            }
            else
            {
                (waitingFor, downWhenAsked) = (pad, [.. AllKeys().Where(hotkeys.IsDown)]);
                hotkeys.PauseForThisFrame();
            }
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Times, "Remove key", whyNot: keys.For(pad) is null ? "No key set." : null))
        {
            StopWaiting();
            saidAboutTheLastKey = null;
            Change(held => held.With(pad, null));
        }

        if (cue is not null)
        {
            ImGui.SameLine();
            Kit.Muted(cue);
        }
    }

    private void HearTheKeyWaitedFor()
    {
        if (waitingFor is not { } pad)
        {
            return;
        }

        hotkeys.PauseForThisFrame();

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
            Bind(pad, new KeyBinding(key, io.KeyCtrl, io.KeyShift, io.KeyAlt));
            StopWaiting();
        }
    }

    // A key the Studio already uses is refused, and a key taken from another pad is said to have moved.
    private void Bind(int pad, KeyBinding binding)
    {
        if (Shortcuts.TakenBy(binding) is { } command)
        {
            saidAboutTheLastKey = $"{binding.Label} is the Studio's shortcut for {Shortcuts.NameOf(command)}, so pad {pad + 1} keeps the key it had. Choose another key.";
            return;
        }

        var hadIt = layouts.Layout.KeysForCues.Sound().PadWith(binding);
        saidAboutTheLastKey = hadIt is { } other && other != pad
            ? $"{binding.Label} was the key of pad {other + 1}. It now fires pad {pad + 1}, and pad {other + 1} has no key."
            : null;
        Change(held => held.With(pad, binding));
    }

    private void StopWaiting() => waitingFor = null;

    // Closing Settings or turning to another page gives up the wait, so a key pressed later is not taken for the answer.
    private void StopWaitingIfThePageWasAway()
    {
        var frame = ImGui.GetFrameCount();
        if (frame - lastDrawnInFrame > 1)
        {
            StopWaiting();
        }

        lastDrawnInFrame = frame;
    }

    private void Change(Func<CueKeys, CueKeys> change)
    {
        layouts.Change(layout => layout with { CueKeys = change(layout.KeysForCues) });
        layouts.PersistChanges();
    }

    private static IEnumerable<int> AllKeys() => Enumerable.Range(FirstKey, LastKey - FirstKey + 1);
}
