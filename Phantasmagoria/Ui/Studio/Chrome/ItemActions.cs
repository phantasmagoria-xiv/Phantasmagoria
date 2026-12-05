using Dalamud.Interface;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Ui.Studio.Chrome;

// One thing done to the selection, drawn as a button on its card and as a wedge of the wheel under the pointer.
internal sealed record ItemAction(string Name, FontAwesomeIcon Icon, string Tip, Action Run, string? WhyNot = null, bool IsLit = false, bool IsDelete = false);

// The eight things most often done to what is selected. Each runs what its button in the dock or the Inspector runs.
internal sealed class ItemActions(Workbench bench)
{
    public IReadOnlyList<ItemAction> InARow()
    {
        var selection = bench.Selection;
        var whyNot = bench.WhyNoEditing();
        var allHidden = selection.All.All(bench.Kept.Hidden.Contains);
        var allLocked = selection.All.All(selection.Locked.Contains);
        return
        [
            Handle("Move", FontAwesomeIcon.ArrowsAlt, "Move handle", GizmoAction.Move),
            Handle("Turn", FontAwesomeIcon.SyncAlt, "Turn handle", GizmoAction.Turn),
            Handle("Scale", FontAwesomeIcon.ExpandArrowsAlt, "Scale handle", GizmoAction.Scale),
            new("Duplicate", FontAwesomeIcon.Clone, Shortcuts.WithShortcut("Duplicate", StudioCommand.DuplicateSelection), bench.DuplicateSelection, whyNot),
            new(
                allHidden ? "Show" : "Hide",
                allHidden ? FontAwesomeIcon.EyeSlash : FontAwesomeIcon.Eye,
                Shortcuts.WithShortcut(allHidden ? "Show again" : "Hide for you. Guests still see it", StudioCommand.HideOrShowSelection),
                bench.HideOrShowSelection,
                IsLit: allHidden),
            new(
                allLocked ? "Unlock" : "Lock",
                allLocked ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen,
                allLocked ? "Allow moving, changing and deleting" : "Guard against moving, changing and deleting",
                () => bench.LockOrUnlock([.. bench.Selection.All]),
                IsLit: allLocked),
            new(
                "Frame",
                FontAwesomeIcon.Expand,
                Shortcuts.WithShortcut("Frame the selection", StudioCommand.FrameSelection),
                bench.FrameSelection,
                bench.WhyNoFraming),
            new("Delete", FontAwesomeIcon.Trash, Shortcuts.WithShortcut("Delete", StudioCommand.DeleteSelection), bench.DeleteSelection, whyNot, IsDelete: true),
        ];
    }

    // Clockwise from the top, with Delete at the foot, furthest from where the hand rests.
    public IReadOnlyList<ItemAction> RoundTheWheel()
    {
        var row = InARow();
        return [row[0], row[1], row[2], row[3], row[7], row[6], row[5], row[4]];
    }

    private ItemAction Handle(string name, FontAwesomeIcon icon, string tip, GizmoAction action)
    {
        var selection = bench.Selection;
        return new(name, icon, tip, () => selection.Handle(action), IsLit: selection.GizmoShown && selection.Action == action);
    }
}
