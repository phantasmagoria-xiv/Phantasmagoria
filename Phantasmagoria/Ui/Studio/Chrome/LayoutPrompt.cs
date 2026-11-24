using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Shells.World;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

// Said once, under the Studio's window: there is a second layout, a preview, and trying it moves and loses nothing.
// Either answer is kept, and it is never said in the middle of a show.
internal sealed class LayoutPrompt(Workbench bench, Func<bool> aCueIsPlaying, Func<bool> isLiveWithGuests, Func<bool> theGameIsOnAPad)
{
    private const float Width = 440f;
    private const float Margin = 8f;

    private readonly Piece piece = new("layout-prompt");

    // Hung from the foot of the window, and kept inside the game's view where the window reaches its foot.
    public void Draw(Vector2 footOfTheWindow)
    {
        var layouts = bench.Layouts;
        if (!ShellPrompt.IsDue(layouts.Layout))
        {
            layouts.Change(ShellPrompt.Settled);
            return;
        }

        if (!ShellPrompt.MayBeShown(layouts.Layout, aCueIsPlaying(), isLiveWithGuests()))
        {
            return;
        }

        var screen = ImGui.GetMainViewport();
        var margin = Kit.Scaled(Margin);
        var lowest = screen.WorkPos.Y + screen.WorkSize.Y - piece.Size.Y - margin;
        using var shown = piece.Begin(new Vector2(footOfTheWindow.X, MathF.Min(footOfTheWindow.Y + margin, lowest)), new Vector2(0.5f, 0f), Kit.Scaled(Width));
        if (!shown)
        {
            return;
        }

        var onAPad = theGameIsOnAPad();
        Kit.Heading("New layout: World-first (preview)");
        ImGui.TextWrapped("Panels round the edges of the view, the room left clear. Trying it loses nothing.");
        if (onAPad)
        {
            Kit.Notice(FontAwesomeIcon.Gamepad, "World-first needs a mouse. On a controller, keep the classic window.", Palette.Caution);
        }

        var recommended = ShellPrompt.Recommended(onAPad);
        if (Kit.Button("Try World-first", colour: recommended == Shell.World ? Palette.Accent : null))
        {
            Answer(Shell.World);
        }

        ImGui.SameLine();
        if (Kit.Button("Keep the classic window", colour: recommended == Shell.Classic ? Palette.Accent : null))
        {
            Answer(Shell.Classic);
        }

        Kit.MutedWrapped($"Asked only once. Switch later in Settings, Studio page, or with {Shortcuts.LabelOf(StudioCommand.SwapLayout)}.");
    }

    private void Answer(Shell chosen)
    {
        bench.Layouts.Change(layout => ShellPrompt.Answered(layout, chosen));
        bench.Layouts.PersistChanges();
    }
}
