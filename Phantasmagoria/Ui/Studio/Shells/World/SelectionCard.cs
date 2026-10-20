using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Panels;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// The Inspector's editors, each of which the card asks for its short form.
internal sealed record CardEditors(
    TransformEditor Transform,
    LightEditor Lights,
    FurnishingEditor Furnishings,
    EffectEditor Effects,
    SignEditor Sign,
    CoverEditor Cover,
    ZoneEditor Zones,
    StateEditor States);

// A small card beside what is selected: what is done to it most, and the few rows of the Inspector its kind is most
// often selected for. It follows its item as the camera moves, never stands over it, and holds still while it is in
// use. Dragged, or pinned, it stays where it was put and serves whatever is selected.
internal sealed class SelectionCard(Workbench bench, IGameGui gameGui, Slots slots, ItemActions actions, ArrangeTools arrange, CardEditors editors, GizmoOverlay gizmo, WorldPicker picker)
{
    private const string Id = "card";
    private const float Width = 268f;
    private const float DotEvery = 7f;

    private readonly Piece piece = new(Id, slots, EdgeSlot.Right, stepsAside: false, inTheWay: false, fade: FadeKind.Never);
    private Vector2 shownAt;
    private bool isPlaced;
    private bool isHeld;
    private bool isBrief;
    private int briefFor = -1;
    private int closedFor = -1;

    public IReadOnlyList<Piece> Pieces => [piece];

    // Every frame World-first shows a building workspace. The card keeps inside the room it is given and off the drawers.
    public void Draw(ScreenBox room, IReadOnlyList<ScreenBox> drawers)
    {
        var (selection, facts) = (bench.Selection, bench.Facts);
        if (facts.IsEmpty || closedFor == selection.Changes || bench.Placement.IsArmed || Anchor() is not { } world)
        {
            isPlaced = false;
            return;
        }

        var isPinned = slots.WasDragged(Id);
        var isInView = gameGui.WorldToScreen(world, out var item, out var inView) && inView;
        if (!isInView && !isPinned)
        {
            isPlaced = false;
            return;
        }

        if (briefFor != selection.Changes)
        {
            (briefFor, isBrief) = (selection.Changes, false);
        }

        var size = piece.Size is { Y: > 0f } known ? known : new Vector2(Kit.Scaled(Width), Kit.Scaled(Width));
        if (isInView && !isHeld)
        {
            var wanted = CardPlacement.Beside(item, Footprint(item), size, room, drawers, Kit.Scaled(CardPlacement.Gap), Kit.Scaled(CardPlacement.Clearance));
            shownAt = isPlaced ? CardPlacement.Followed(shownAt, wanted, ImGui.GetIO().DeltaTime, slots.LessMotion, Kit.Scaled(CardPlacement.LeastMove)) : wanted;
            isPlaced = true;
        }

        if (isInView && piece.WasDrawnLately)
        {
            DrawTheLine(item);
        }

        using var shown = piece.Begin(shownAt, Vector2.Zero, Kit.Scaled(Width));
        if (!shown)
        {
            return;
        }

        DrawTitle(facts, isPinned);
        DrawActions();
        ImGui.Separator();
        DrawRows(facts);
        ImGui.Separator();
        DrawFoot(facts);

        // A card taller than nearly half the screen keeps its first rows, until something else is selected.
        isBrief |= CardPlacement.IsTooTall(ImGui.GetCursorPosY(), slots.Screen.Size.Y);
        var isOver = ImGui.IsWindowHovered(ImGuiHoveredFlags.RootAndChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem | ImGuiHoveredFlags.AllowWhenBlockedByPopup);
        var isInUse = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && ImGui.IsAnyItemActive();
        isHeld = piece.IsInTheHand || isOver || isInUse || (isHeld && Kit.APopupIsOpen);
    }

    // All of the selection the card must leave in sight: where it stands, the outline of each furnishing in it, and the
    // arms of its handle.
    private ScreenBox Footprint(Vector2 item) =>
        ScreenBox.Around([item, .. bench.Selection.All.SelectMany(picker.OutlineOf), .. gizmo.Reach]) ?? new ScreenBox(item, item);

    private Vector3? Anchor()
    {
        var selection = bench.Selection;
        return selection.IsSeveral ? bench.Scene.CentreOf(selection.All)
            : selection.Selected is { } id ? bench.Scene.PlacementOf(id)?.Position
            : null;
    }

    // Dots from the item to the nearest point of the card, so it is plain whose card it is.
    private void DrawTheLine(Vector2 item)
    {
        var (min, max) = piece.Rect;
        var end = Vector2.Clamp(item, min, max);
        var length = Vector2.Distance(item, end);
        if (length < 1f)
        {
            return;
        }

        var canvas = ImGui.GetBackgroundDrawList();
        var (ink, step) = (Palette.Packed(Palette.Faded(Palette.Accent, 0.8f)), Kit.Scaled(DotEvery));
        for (var along = step; along < length; along += step)
        {
            canvas.AddCircleFilled(Vector2.Lerp(item, end, along / length), Kit.Scaled(1.5f), ink, 8);
        }
    }

    private void DrawTitle(SelectionFacts facts, bool isPinned)
    {
        var selection = bench.Selection;
        var kind = KindOf(facts);
        var buttons = Kit.IconButtonWidth * 2f + ImGui.GetStyle().ItemSpacing.X * 2f;
        ImGui.AlignTextToFramePadding();
        Kit.Icon(InspectorPanel.IconOf(facts, bench), Palette.Accent);
        ImGui.SameLine();
        var name = facts.IsSingle && selection.Selected is { } id ? bench.LabelOf(id) : facts.Describe();
        var room = ImGui.GetContentRegionAvail().X - buttons;
        var kindFits = facts.IsSingle && ImGui.CalcTextSize(name).X + ImGui.CalcTextSize(kind).X + ImGui.GetStyle().ItemSpacing.X <= room;
        ImGui.TextUnformatted(Kit.Fitted(name, room));
        Kit.Tip(facts.IsSingle ? $"{name}\n{kind}" : name);
        if (kindFits)
        {
            ImGui.SameLine();
            Kit.Muted(kind);
        }

        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - Kit.IconButtonWidth * 2f - ImGui.GetStyle().ItemSpacing.X);
        var tip = isPinned
            ? "Pinned here. Click to follow the selection again."
            : "Pin the card here, or drag it.";
        if (Kit.IconButton(isPinned ? FontAwesomeIcon.MapPin : FontAwesomeIcon.Thumbtack, tip, lit: isPinned, bare: true))
        {
            if (isPinned)
            {
                slots.PutBack(Id);
            }
            else
            {
                slots.Drop(Id, new ScreenBox(piece.Rect.Min, piece.Rect.Max));
            }
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Times, "Close until the next selection", bare: true))
        {
            closedFor = selection.Changes;
        }
    }

    private void DrawActions()
    {
        var first = true;
        foreach (var action in actions.InARow())
        {
            if (!first)
            {
                ImGui.SameLine(0f, Kit.Scaled(3f));
            }

            first = false;
            if (Kit.IconButton(action.Icon, action.Tip, action.WhyNot, action.IsLit, action.IsDelete ? Palette.Bad : null))
            {
                action.Run();
            }
        }
    }

    // What they share when several are selected. For one, the rows its kind is most often selected for.
    private void DrawRows(SelectionFacts facts)
    {
        if (!facts.IsSingle)
        {
            DrawSeveral(facts);
        }
        else if (facts.Lights == 1)
        {
            editors.Lights.DrawShort(isBrief);
        }
        else if (facts.Effects == 1)
        {
            editors.Effects.DrawShort(isBrief);
        }
        else if (facts.Zones == 1)
        {
            editors.Zones.DrawShort(isBrief);
        }
        else if (editors.Sign.Takes(facts))
        {
            editors.Sign.DrawShort(isBrief);
        }
        else
        {
            DrawFurnishing(facts);
        }
    }

    private void DrawFurnishing(SelectionFacts facts)
    {
        var isAPicture = bench.Selection.Selected is { } id && bench.Scene.Furnishings.Find(item => item.Id == id) is { Model.IsPoster: true };
        if (isAPicture)
        {
            editors.Cover.DrawShort();
            editors.Transform.Draw(facts, isBrief ? TransformRows.Scale : TransformRows.Scale | TransformRows.Position);
            return;
        }

        editors.Transform.Draw(facts, isBrief ? TransformRows.Position : TransformRows.Position | TransformRows.Rotation);
        editors.Furnishings.DrawShort();
        if (editors.States.HasStatesFor(facts))
        {
            editors.States.Draw(brief: true);
        }
    }

    private void DrawSeveral(SelectionFacts facts)
    {
        if (facts.Lights == facts.Count)
        {
            editors.Lights.DrawShort(isBrief);
        }
        else if (facts.Effects == facts.Count)
        {
            editors.Effects.DrawShort(isBrief);
        }
        else if (facts.Furnishings == facts.Count)
        {
            editors.Furnishings.DrawShort();
        }

        if (!isBrief)
        {
            editors.Transform.Draw(facts);
        }

        ImGui.AlignTextToFramePadding();
        Kit.Muted("Line up");
        arrange.Draw(new ChromeRoom(Roomy: false, InAPiece: true), bench.WhyNoEditing());
    }

    private void DrawFoot(SelectionFacts facts)
    {
        const string AllProperties = "All properties";
        ImGui.AlignTextToFramePadding();
        var folder = facts.SharedGroup is { } group ? $"In {group}" : facts.AnyIsGrouped ? "In several groups" : "Not in a group";
        Kit.Muted(Kit.Fitted(folder, ImGui.GetContentRegionAvail().X - Kit.ButtonWidth(AllProperties) - ImGui.GetStyle().ItemSpacing.X));
        ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - Kit.ButtonWidth(AllProperties));
        if (Kit.Button(AllProperties, "Open in the Inspector."))
        {
            bench.LookAtTheSelection();
            bench.ShowPanel("Inspector");
        }
    }

    private string KindOf(SelectionFacts facts)
    {
        if (facts.Furnishings != 1)
        {
            return facts.Lights == 1 ? "Light" : facts.Effects == 1 ? "Effect" : "Zone";
        }

        var model = bench.Selection.Selected is { } id ? bench.Scene.Furnishings.Find(item => item.Id == id)?.Model : null;
        return model switch
        {
            { IsText: true } => "Text",
            { IsPoster: true } => "Picture",
            { IsMade: true } => "Model",
            _ => "Furnishing",
        };
    }
}
