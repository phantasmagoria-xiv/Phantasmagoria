using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Place: stops what is armed, arms the last thing again, or opens the Library to choose. Short of room it keeps its icon.
internal sealed class PlaceTools(Workbench bench)
{
    // How much narrower it is as an icon alone.
    public static float WidthOfItsWords => Kit.IconTextButtonWidth(FontAwesomeIcon.Crosshairs, "Place") - Kit.IconButtonWidth;

    public void Draw(ChromeRoom room, string? whyNot)
    {
        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.Crosshairs, "Place"));
        if (bench.Placement.IsArmed)
        {
            if (Kit.IconTextOrIconButton(room.Roomy, FontAwesomeIcon.Crosshairs, "Place", $"Placing {bench.Placement.Label}. Click to stop (Esc).", colour: Palette.Accent, fill: Palette.Faded(Palette.Accent, 0.3f)))
            {
                bench.StopPlacing();
            }
        }
        else if (bench.Brush is { } brush)
        {
            if (Kit.IconTextOrIconButton(room.Roomy, FontAwesomeIcon.Crosshairs, "Place", Shortcuts.WithShortcut($"Place {brush.Label} again", StudioCommand.PlaceAgain), whyNot))
            {
                bench.PlaceAgain();
            }
        }
        else if (Kit.IconTextOrIconButton(room.Roomy, FontAwesomeIcon.Crosshairs, "Place", "Choose what to place in the Library.", whyNot))
        {
            bench.ShowPanel(Workspaces.Library);
        }
    }
}
