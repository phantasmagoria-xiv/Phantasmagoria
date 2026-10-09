using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Place: stops what is armed, arms the last thing again, or opens the Library to choose.
internal sealed class PlaceTools(Workbench bench)
{
    public void Draw(ChromeRoom room, string? whyNot)
    {
        room.Next(Kit.IconTextButtonWidth(FontAwesomeIcon.Crosshairs, "Place"));
        if (bench.Placement.IsArmed)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Crosshairs, "Place", $"Placing {bench.Placement.Label}. Click to stop (Esc).", colour: Palette.Accent, fill: Palette.Faded(Palette.Accent, 0.3f)))
            {
                bench.StopPlacing();
            }
        }
        else if (bench.Brush is { } brush)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Crosshairs, "Place", Shortcuts.WithShortcut($"Place {brush.Label} again: click in the world to place it", StudioCommand.PlaceAgain), whyNot))
            {
                bench.PlaceAgain();
            }
        }
        else if (Kit.IconTextButton(FontAwesomeIcon.Crosshairs, "Place", "Choose what to place. Opens the Library with furnishings, text, pictures, lights, zones and more. Click an entry to pick it up.", whyNot))
        {
            bench.ShowPanel(Workspaces.Library);
        }
    }
}
