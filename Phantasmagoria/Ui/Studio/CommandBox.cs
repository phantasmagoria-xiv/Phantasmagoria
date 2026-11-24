using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

// One box to do anything from: type a few letters, pick with the arrow keys, Enter runs it.
internal sealed class CommandBox(Workbench bench, StudioCommands commands)
{
    private const string Popup = "command-box";
    private const int MostShown = 14;
    private const float Width = 460f;

    private static readonly string Hint = $"{Shortcuts.LabelOf(StudioCommand.OpenCommandBox)}: do anything";

    private IReadOnlyList<StudioAction> all = [];
    private IReadOnlyList<StudioAction> found = [];
    private string typed = string.Empty;
    private string? searched;
    private int chosen;
    private bool chosenWantsToBeSeen;

    public static float FullWidth => Kit.Scaled(190f);

    public bool IsOpen { get; private set; }

    // In a piece narrower than the box itself, the box is kept inside the game's view and not inside the piece.
    public void Draw(bool withLabel, bool withinTheScreen = false)
    {
        var corner = ImGui.GetCursorScreenPos();
        var pressed = withLabel ? DrawField() : Kit.IconButton(FontAwesomeIcon.Search, $"Do anything ({Shortcuts.LabelOf(StudioCommand.OpenCommandBox)})");
        if (pressed || bench.CommandBoxIsWanted)
        {
            bench.CommandBoxIsWanted = false;
            (all, typed, searched, chosen) = (commands.All(), string.Empty, null, 0);
            ImGui.OpenPopup(Popup);
        }

        var width = Kit.Scaled(Width);
        var (roomFrom, roomWidth) = withinTheScreen
            ? (ImGui.GetMainViewport().WorkPos.X, ImGui.GetMainViewport().WorkSize.X)
            : (ImGui.GetWindowPos().X, ImGui.GetWindowSize().X);
        var left = MathF.Min(corner.X, roomFrom + roomWidth - width - ImGui.GetStyle().WindowPadding.X);
        ImGui.SetNextWindowPos(new Vector2(MathF.Max(left, roomFrom), corner.Y + ImGui.GetFrameHeightWithSpacing()), ImGuiCond.Appearing);
        ImGui.SetNextWindowSize(new Vector2(width, 0f));
        using var popup = ImRaii.Popup(Popup);
        IsOpen = popup;
        if (popup)
        {
            DrawSearch();
        }
    }

    private static bool DrawField()
    {
        bool pressed;
        using (ImRaii.PushColor(ImGuiCol.Button, Palette.Base))
        using (ImRaii.PushColor(ImGuiCol.Text, Palette.Muted))
        using (ImRaii.PushStyle(ImGuiStyleVar.ButtonTextAlign, new Vector2(0f, 0.5f)))
        using (ImRaii.PushStyle(ImGuiStyleVar.FrameBorderSize, 1f))
        {
            pressed = ImGui.Button($"{Hint}###command-box-field", new Vector2(FullWidth, ImGui.GetFrameHeight()));
            Kit.Mark("Command box");
        }

        Kit.Tip("Place, fire a cue, find an item, switch workspace.");
        return pressed;
    }

    private void DrawSearch()
    {
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(-float.Epsilon);
        var entered = ImGui.InputTextWithHint("##typed", "Place, fire, select, use, open…", ref typed, 64, ImGuiInputTextFlags.EnterReturnsTrue);
        if (typed != searched)
        {
            (searched, chosen, chosenWantsToBeSeen) = (typed, 0, true);
            found = CommandSearch.Ranked(typed, all, action => action.Searched, MostShown);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            ImGui.CloseCurrentPopup();
            return;
        }

        StepWithTheArrowKeys();
        if (found.Count == 0)
        {
            Kit.MutedWrapped("Nothing matches. Try fewer letters.");
            return;
        }

        for (var index = 0; index < found.Count; index++)
        {
            if (DrawRow(index, found[index]) || (entered && index == chosen))
            {
                Run(found[index]);
                return;
            }
        }

        ImGui.Separator();
        Kit.Muted(all.Count > found.Count ? $"Up/Down to choose · Enter to run · {all.Count} in all" : "Up/Down to choose · Enter to run");
    }

    private void StepWithTheArrowKeys()
    {
        var step = (ImGui.IsKeyPressed(ImGuiKey.DownArrow) ? 1 : 0) - (ImGui.IsKeyPressed(ImGuiKey.UpArrow) ? 1 : 0);
        if (step != 0 && found.Count > 0)
        {
            (chosen, chosenWantsToBeSeen) = ((chosen + step + found.Count) % found.Count, true);
        }
    }

    private bool DrawRow(int index, StudioAction action)
    {
        using var id = ImRaii.PushId(index);
        using var faint = ImRaii.PushColor(ImGuiCol.Text, Palette.Muted, action.WhyNot is not null);
        var corner = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        var aside = action.Shortcut is { } keys ? $"{action.Kind}  ·  {keys}" : action.Kind;
        var asideWidth = ImGui.CalcTextSize(aside).X;
        var pressed = ImGui.Selectable(Kit.Fitted(action.Title, width - asideWidth - Kit.Scaled(16f)), index == chosen, ImGuiSelectableFlags.DontClosePopups);
        if (ImGui.IsItemHovered() && ImGui.GetIO().MouseDelta != Vector2.Zero)
        {
            chosen = index;
        }

        if (index == chosen && chosenWantsToBeSeen)
        {
            chosenWantsToBeSeen = false;
            ImGui.SetScrollHereY();
        }

        Kit.Tip(action.WhyNot);
        ImGui.GetWindowDrawList().AddText(new Vector2(corner.X + width - asideWidth, corner.Y), Palette.Packed(Palette.Muted), aside);
        return pressed;
    }

    private void Run(StudioAction action)
    {
        if (action.WhyNot is { } whyNot)
        {
            bench.Say($"{action.Title}: {whyNot}", isBad: true);
        }
        else
        {
            action.Run();
        }

        ImGui.CloseCurrentPopup();
    }
}
