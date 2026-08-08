using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The catalogue of furnishings that may be placed, with the game's own icons, as a list or as a wall of tiles.
internal sealed class FurnishingBrowser : IStudioPanel, IPlaceableSource
{
    private const int LargestBatch = 200;

    private readonly Workbench bench;
    private readonly FurnishingCatalogue catalogue;
    private readonly GameIcon icons;
    private readonly Placer placer;
    private readonly Action<int> drawListRow;
    private readonly Action<int> drawTileRow;

    private string search = string.Empty;
    private string? searched;
    private CatalogueEntry[] found = [];
    private CatalogueEntry? chosen;
    private bool asTiles;
    private int tilesPerRow = 1;

    public FurnishingBrowser(Workbench bench, FurnishingCatalogue catalogue, GameIcon icons)
    {
        this.bench = bench;
        this.catalogue = catalogue;
        this.icons = icons;
        placer = new Placer(bench, this, "furnishings", LargestBatch, 0.2f, 3f, 0.6f, whyNoRoom: WhyNoRoom);
        drawListRow = DrawListRow;
        drawTileRow = DrawTileRow;
    }

    public string Title => "Furnishings";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Couch;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "furnishing";

    public IEnumerable<Placeable> Placeables => catalogue.Search(string.Empty, int.MaxValue).Select(entry => new Placeable(entry.Name, () => Choose(entry)));

    private static float IconSide => Kit.Scaled(32f);

    private static float TileSide => Kit.Scaled(52f);

    public void Draw()
    {
        var whyNot = bench.WhyNoEditing(CapabilityId.Furnishing);
        if (whyNot is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, whyNot, Palette.Caution);
        }

        DrawSearch();
        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("catalogue", Columns.ListSize(wide), true))
        {
            if (list)
            {
                DrawCatalogue();
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var options = ImRaii.Group();
        DrawChosen();
        placer.Draw(chosen?.Name, whyNot, AddAround, scene => scene with { Furnishings = scene.Furnishings.RemoveAll(item => item.Model.IsHousingItem) }, bench.Scene.Furnishings.Count(item => item.Model.IsHousingItem));
    }

    private void DrawSearch()
    {
        var trailing = Kit.IconButtonWidth + Kit.Scaled(150f) + ImGui.GetStyle().ItemSpacing.X * 2f;
        Kit.Search("##search", "Search furnishings by name", ref search, ImGui.GetContentRegionAvail().X - trailing);
        if (search != searched)
        {
            searched = search;
            found = [.. catalogue.Search(search.Trim(), int.MaxValue)];
        }

        ImGui.SameLine();
        if (Kit.IconButton(asTiles ? FontAwesomeIcon.List : FontAwesomeIcon.Th, asTiles ? "Show as list" : "Show as tiles", lit: asTiles))
        {
            asTiles = !asTiles;
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Kit.Muted($"{found.Length} of {catalogue.AllowedCount}");
        Kit.Tip($"Only furnishings players can actually get in the game are listed. {catalogue.KeptOut.Count} others are left out.");
    }

    private void DrawCatalogue()
    {
        if (found.Length == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Search, "Nothing matches", "Try fewer letters. Only furnishings players can actually get in the game are listed.");
            return;
        }

        if (asTiles)
        {
            var pitch = TileSide + ImGui.GetStyle().ItemSpacing.X;
            tilesPerRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + ImGui.GetStyle().ItemSpacing.X) / pitch));
            RowClip.Draw((found.Length + tilesPerRow - 1) / tilesPerRow, TileSide, drawTileRow);
        }
        else
        {
            RowClip.Draw(found.Length, IconSide, drawListRow);
        }
    }

    private void DrawListRow(int index)
    {
        var entry = found[index];
        using var id = ImRaii.PushId(index);
        var corner = ImGui.GetCursorScreenPos();
        if (ImGui.Selectable("##entry", entry == chosen, ImGuiSelectableFlags.None, new Vector2(0f, IconSide)))
        {
            Choose(entry);
        }

        icons.DrawAt(corner, entry.IconId, IconSide);
        var canvas = ImGui.GetWindowDrawList();
        var textTop = corner.Y + (IconSide - ImGui.GetFontSize()) / 2f;
        var nameLeft = corner.X + IconSide + ImGui.GetStyle().ItemSpacing.X;
        canvas.AddText(new Vector2(nameLeft, textTop), Palette.Packed(Palette.Text), entry.Name);
        var kind = entry.Model.Kind == FurnishingKind.Outdoor ? "outdoor" : "indoor";
        var kindLeft = corner.X + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(kind).X - ImGui.GetStyle().FramePadding.X;
        if (kindLeft > nameLeft + ImGui.CalcTextSize(entry.Name).X + ImGui.GetStyle().ItemSpacing.X)
        {
            canvas.AddText(new Vector2(kindLeft, textTop), Palette.Packed(Palette.Muted), kind);
        }
    }

    private void DrawTileRow(int row)
    {
        var first = row * tilesPerRow;
        var last = Math.Min(first + tilesPerRow, found.Length);
        for (var index = first; index < last; index++)
        {
            if (index > first)
            {
                ImGui.SameLine();
            }

            var entry = found[index];
            using var id = ImRaii.PushId(index);
            var corner = ImGui.GetCursorScreenPos();
            if (ImGui.InvisibleButton("##tile", new Vector2(TileSide, TileSide)))
            {
                Choose(entry);
            }

            Kit.Tip(entry.Name);
            var canvas = ImGui.GetWindowDrawList();
            var far = corner + new Vector2(TileSide, TileSide);
            var rounding = Kit.Scaled(4f);
            canvas.AddRectFilled(corner, far, Palette.Packed(ImGui.IsItemHovered() ? Palette.Pressed : Palette.Raised), rounding);
            icons.DrawAt(corner + new Vector2(Kit.Scaled(4f)), entry.IconId, TileSide - Kit.Scaled(8f));
            if (entry == chosen)
            {
                canvas.AddRect(corner, far, Palette.Packed(Palette.Accent), rounding, ImDrawFlags.None, MathF.Max(2f, 2f * Kit.Scale));
            }
        }
    }

    // Choosing is placing: the furnishing goes on the pointer at once.
    private void Choose(CatalogueEntry entry)
    {
        chosen = entry;
        if (bench.WhyNoEditing(CapabilityId.Furnishing) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(new Brush(this, entry.Name, AddAround, WhyNoRoom));
    }

    private void DrawChosen()
    {
        if (chosen is null)
        {
            Kit.MutedWrapped("Click a furnishing to pick it up, then click in the world to place it.");
            return;
        }

        icons.Draw(chosen.IconId, Kit.Scaled(40f));
        ImGui.SameLine();
        using var name = ImRaii.Group();
        ImGui.TextUnformatted(chosen.Name);
        Kit.Muted(chosen.Model.Kind == FurnishingKind.Outdoor ? $"Outdoor {chosen.Model.ModelKey}" : $"Indoor {chosen.Model.ModelKey}");
    }

    private static string? WhyNoRoom(Scene scene) => SceneBudget.WhyNoRoomFor(scene, furnishings: 1);

    private void AddAround(Vector3 centre, float headingDegrees)
    {
        if (chosen is null)
        {
            return;
        }

        var facing = new Orientation(headingDegrees, 0f, 0f).ToQuaternion();
        var added = GridFormation.Around(centre, placer.Count, placer.Spacing)
            .Select(spot => new SceneFurnishing(Guid.NewGuid(), chosen.Model, spot with { Rotation = facing }))
            .ToArray();
        if (bench.Apply(scene => scene with { Furnishings = scene.Furnishings.AddRange(added) }))
        {
            bench.Selection.Selected = added[^1].Id;
        }
        else
        {
            bench.Say(SceneBudget.NoRoomForFurnishings, isBad: true);
        }
    }
}
