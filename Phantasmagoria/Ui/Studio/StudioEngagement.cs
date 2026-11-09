using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.UI;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Shells;
using Phantasmagoria.Ui.Studio.Shells.World;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// The one answer to "may the Studio's keys be heard", for shortcuts and cue keys alike, and what Esc does first.
// The classic window answers with its focus. World-first has no window to hold focus: there a Ctrl chord is heard
// whenever the Studio is open and nothing is being typed, and a bare key only while the Studio was the last thing touched.
internal sealed class StudioEngagement(StudioShells shells, Workbench bench, CommandBox commandBox, GizmoOverlay gizmo, WorldPicker picker, ActionWheel wheel)
{
    private readonly StudioTouch touch = new();
    private bool escapeHadSomethingSmallerToClose;
    private bool somethingSmallerTakesEscape;
    private int askedInFrame = -1;
    private bool escapeWasDown;
    private bool aButtonWasDown;
    private bool theLeftButtonWasDown;
    private bool wasPlacing;

    public bool HearsChords => shells.IsEngaged && !TheGameIsBeingTypedInto();

    public bool HearsBareKeys => HearsChords && (shells.InForce == Shell.Classic || touch.IsFresh(Environment.TickCount64));

    // Esc stops the placing, closes a menu or the command box, or leaves a text box first. Only then does it do more.
    // What Esc closed is already gone in the frame it is pressed, so the frame before is remembered.
    public bool SomethingSmallerTakesEscape
    {
        get
        {
            var frame = ImGui.GetFrameCount();
            if (frame != askedInFrame)
            {
                var somethingSmaller = ImGui.GetIO().WantTextInput || Kit.APopupIsOpen;
                somethingSmallerTakesEscape = bench.Placement.HoldsEscape || commandBox.IsOpen || wheel.HoldsEscape || somethingSmaller || escapeHadSomethingSmallerToClose;
                (escapeHadSomethingSmallerToClose, askedInFrame) = (somethingSmaller, frame);
            }

            return somethingSmallerTakesEscape;
        }
    }

    // Once a frame while the Studio is open, after the layout has drawn.
    public void Follow()
    {
        var takenBySomethingSmaller = SomethingSmallerTakesEscape;
        if (shells.InForce != Shell.World)
        {
            return;
        }

        var aButtonIsDown = SystemKeys.IsDown(SystemKeys.LeftMouseButton) || SystemKeys.IsDown(SystemKeys.RightMouseButton);
        var touchesTheStudio = aButtonIsDown && (shells.HasFocus && ImGui.GetIO().WantCaptureMouse || gizmo.HasThePointer || bench.Placement.IsArmed);
        touch.Follow(touchesTheStudio || picker.PickedThisFrame || wheel.IsOpen, aButtonIsDown && !aButtonWasDown && !ImGui.GetIO().WantCaptureMouse, Environment.TickCount64);
        aButtonWasDown = aButtonIsDown;

        // A click in the world, not one on a handle or one that places, closes the drawers not pinned open. The click that
        // places may end the placing before this is asked, so placing in the frame before counts too.
        var theLeftButtonIsDown = SystemKeys.IsDown(SystemKeys.LeftMouseButton);
        var placing = bench.Placement.IsArmed;
        if (theLeftButtonIsDown && !theLeftButtonWasDown && !ImGui.GetIO().WantCaptureMouse && !gizmo.HasThePointer && !placing && !wasPlacing)
        {
            shells.LetGoOfDrawers();
        }

        (theLeftButtonWasDown, wasPlacing) = (theLeftButtonIsDown, placing);

        var escapeIsDown = SystemKeys.IsDown(SystemKeys.Escape);
        if (escapeIsDown && !escapeWasDown && HearsBareKeys && !bench.IsFocused)
        {
            var somethingIsSelected = bench.Workspace != Workspace.Perform && bench.Selection.All.Count > 0;
            StepDown(EscapeLadder.Next(takenBySomethingSmaller, somethingIsSelected, shells.ADrawerWouldClose));
        }

        escapeWasDown = escapeIsDown;
    }

    private void StepDown(EscapeStep step)
    {
        if (step == EscapeStep.ClearTheSelection)
        {
            bench.Selection.Select([]);
        }
        else if (step == EscapeStep.CloseTheDrawer)
        {
            shells.LetGoOfDrawers();
        }
    }

    public static unsafe bool TheGameIsBeingTypedInto()
    {
        var module = RaptureAtkModule.Instance();
        return module != null && module->AtkModule.IsTextInputActive();
    }
}
