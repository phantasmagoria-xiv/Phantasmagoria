using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Lining the selection up, spacing it out, dropping it to the floor, and framing it in the camera.
internal sealed class ArrangeTools(Workbench bench)
{
    public void Draw(ChromeRoom room, string? whyNot)
    {
        var movable = bench.Selection.Movable.Count;
        var fewerThanTwo = whyNot ?? (movable < 2 ? "Select two or more unlocked items." : null);
        var fewerThanThree = whyNot ?? (movable < 3 ? "Select three or more unlocked items." : null);
        var none = whyNot ?? (movable == 0 ? "Select something unlocked." : null);

        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.GripLinesVertical, "Align on X to the first selected", fewerThanTwo))
        {
            bench.AlignSelection(AlignAxis.X);
        }

        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.GripLines, "Align on Z to the first selected", fewerThanTwo))
        {
            bench.AlignSelection(AlignAxis.Z);
        }

        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.EllipsisH, "Space evenly", fewerThanThree))
        {
            bench.DistributeSelection();
        }

        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.LevelDownAlt, "Drop to the floor", none))
        {
            bench.DropSelection();
        }

        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.Expand, Shortcuts.WithShortcut("Frame the selection", StudioCommand.FrameSelection), bench.WhyNoFraming))
        {
            bench.FrameSelection();
        }
    }
}
