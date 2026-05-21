using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// Fires the first pads of the cue pad from the keys the player chose. Never while something is being typed, here or in the game.
internal sealed class CueHotkeys(CueDeck deck, IKeyState keys, StudioLayoutStore layouts)
{
    private readonly CueKeyListener listener = new();

    private int pausedInFrame = -2;

    // Asked for in every frame the settings page is on screen waiting for a key, so choosing a key does not fire the cue it belonged to.
    // It lapses by itself once the page stops asking, however the page went away.
    public void PauseForThisFrame() => pausedInFrame = ImGui.GetFrameCount();

    public bool IsPaused => ImGui.GetFrameCount() - pausedInFrame <= 1;

    public void Hear(bool studioHasFocus)
    {
        var chosen = layouts.Layout.KeysForCues;
        var io = ImGui.GetIO();
        var listening = !IsPaused
            && deck.CanFire
            && (studioHasFocus || chosen.EvenWhenTheStudioIsNotFocused)
            && !io.WantTextInput
            && !Kit.APopupIsOpen
            && !TheGameIsBeingTypedInto();
        var cues = deck.Cues;
        foreach (var pad in listener.Heard(IsDown, listening, chosen, io.KeyCtrl, io.KeyShift, io.KeyAlt))
        {
            if (pad < cues.Count)
            {
                deck.Fire(cues[pad].Id);
            }
        }
    }

    public bool IsDown(int key) => keys.IsVirtualKeyValid(key) && keys[key];

    private static unsafe bool TheGameIsBeingTypedInto()
    {
        var module = RaptureAtkModule.Instance();
        return module != null && module->AtkModule.IsTextInputActive();
    }
}
