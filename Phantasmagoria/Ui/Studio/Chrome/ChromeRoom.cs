using Dalamud.Bindings.ImGui;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// What a control of the Studio is told about where it stands: whether its words fit, and whether it is in a row of the
// classic window, which wraps when it runs out, or in a piece of World-first, which grows to hold what is in it.
// Each control is written once and drawn in both layouts.
internal readonly record struct ChromeRoom(bool Roomy, bool InAPiece = false)
{
    public static readonly ChromeRoom Row = new(true);

    public void Next(float widthOfNext)
    {
        if (InAPiece)
        {
            ImGui.SameLine();
        }
        else
        {
            Kit.NextInRow(widthOfNext);
        }
    }

    public void Divider()
    {
        if (InAPiece)
        {
            ImGui.SameLine();
            Kit.UprightLine();
        }
        else
        {
            Kit.RowDivider();
        }
    }
}
