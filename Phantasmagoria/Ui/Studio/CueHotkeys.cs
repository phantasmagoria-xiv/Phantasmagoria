using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui.Studio;

// Fires the first pads of the cue pad from the keys the player chose. Never while something is being typed, here or in the game.
internal sealed class CueHotkeys(CueDeck deck, IKeyState keys, StudioLayoutStore layouts)
{
    private readonly CueKeyListener listener = new();

    // Held while the settings page waits for a key, so choosing a key does not fire the cue it belonged to.
    public bool IsPaused { get; set; }

    public void Hear(bool studioHasFocus)
    {
        var chosen = layouts.Layout.KeysForCues;
        var io = ImGui.GetIO();
        var listening = !IsPaused
            && deck.CanFire
            && (studioHasFocus || chosen.EvenWhenTheStudioIsNotFocused)
            && !io.WantTextInput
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
