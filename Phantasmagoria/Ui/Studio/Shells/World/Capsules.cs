using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// The title row as three capsules along the top of the game's view: where you are, the workspaces, and the ways out.
// What the tool row held on its right, and the way back to the classic window, are in the menu of the first.
internal sealed class Capsules(
    Workbench bench,
    WhereBadge where,
    StandingLine standing,
    WorkspaceSwitch workspaceSwitch,
    WaysOut waysOut,
    SceneMenu scene,
    SharingControls sharing,
    Slots slots,
    Action closeTheStudio)
{
    private const string Menu = "scene-menu";
    private const float MostRoomForTheName = 200f;
    private const float LeastRoomForTheName = 90f;

    private readonly Piece left = new("where", slots, EdgeSlot.TopLeft);
    private readonly Piece middle = new("workspaces", slots, EdgeSlot.Top);
    private readonly Piece right = new("ways-out", slots, EdgeSlot.TopRight);
    private float nameWidth;

    public IReadOnlyList<Piece> Pieces => [left, middle, right];

    public bool HoldsTheCommandBox => right.WasDrawnThisFrame;

    // Short of room, the ways out lose their words first and the venue's name is cut short after. The three are laid
    // out by where their homes are, so one a host dragged away, or that stepped aside, does not push the others about.
    public void Draw(Vector2 corner, Vector2 size, float margin)
    {
        var padding = Kit.Scaled(14f);
        var taken = margin * 4f + middle.Size.X + MathF.Max(left.Size.X - nameWidth, 0f);
        var roomy = size.X - taken - waysOut.Width(roomy: true) - padding >= Kit.Scaled(LeastRoomForTheName);
        var roomForTheName = Math.Clamp(size.X - taken - waysOut.Width(roomy) - padding, 0f, Kit.Scaled(MostRoomForTheName));

        using (var shown = left.Begin(corner + new Vector2(margin, margin), Vector2.Zero))
        {
            if (shown)
            {
                DrawWhere(roomForTheName, briefPill: !roomy);
            }
        }

        using (var shown = right.Begin(corner + new Vector2(size.X - margin, margin), new Vector2(1f, 0f)))
        {
            if (shown)
            {
                waysOut.Draw(new ChromeRoom(roomy, InAPiece: true));
            }
        }

        var half = middle.Size.X / 2f;
        var leftmost = corner.X + margin + left.Size.X + margin + half;
        var centre = Math.Clamp(corner.X + size.X / 2f, leftmost, MathF.Max(leftmost, corner.X + size.X - margin - right.Size.X - margin - half));
        using (var shown = middle.Begin(new Vector2(centre, corner.Y + margin), new Vector2(0.5f, 0f)))
        {
            if (shown)
            {
                workspaceSwitch.Draw();
            }
        }
    }

    private void DrawWhere(float roomForTheName, bool briefPill)
    {
        nameWidth = ImGui.CalcTextSize(Kit.Fitted(where.Name, roomForTheName)).X;
        where.Draw(roomForTheName, briefPill);
        sharing.DrawMenu();
        ImGui.SameLine();
        standing.Draw(brief: true);
        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.CaretDown, "Publishing, the scene's look, snapshots, the layout, and closing the Studio", bare: true))
        {
            ImGui.OpenPopup(Menu);
        }

        using var menu = ImRaii.Popup(Menu);
        if (!menu)
        {
            return;
        }

        if (bench.Stage is not null && !bench.IsClosed)
        {
            Kit.Heading("This scene");
            scene.DrawSharing(roomy: true);
            ImGui.SameLine();
            scene.DrawSnapshots(roomy: true);
            scene.DrawLook(roomy: true);
            ImGui.Separator();
        }

        if (ImGui.MenuItem("Use the classic window", Shortcuts.LabelOf(StudioCommand.SwapLayout)))
        {
            bench.SwapLayout();
        }

        if (ImGui.MenuItem("Close the Studio"))
        {
            closeTheStudio();
        }

        Kit.Tip("Reopen with /phantasm. Esc doesn't close it in this layout.");
    }
}
