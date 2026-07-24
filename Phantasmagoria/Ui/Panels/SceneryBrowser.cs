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

// Models from the game's own zones: rocks, ruins, trees, stalls. They are found by zone and by name, since the game
// has no pictures of them, and placed like furnishings, one at a time or scattered as a patch.
internal sealed class SceneryBrowser : IStudioPanel, IPlaceableSource
{
    private const int LargestBatch = 60;
    private const int MostListed = 5000;
    private static readonly string[] SizeNames = ["Any size", $"Small, under {SceneryCatalogue.SmallYalms:0} yalms", "Medium", $"Large, over {SceneryCatalogue.LargeYalms:0} yalms"];

    private readonly Workbench bench;
    private readonly SceneryCatalogue catalogue;
    private readonly Placer placer;
    private readonly Action<int> drawRow;

    private string search = string.Empty;
    private string? zone;
    private ScenerySize size;
    private (string Search, string? Zone, ScenerySize Size, int Measured, bool Ready)? searched;
    private SceneryEntry[] found = [];
    private SceneryEntry? chosen;
    private bool scattered;

    public SceneryBrowser(Workbench bench, SceneryCatalogue catalogue)
    {
        this.bench = bench;
        this.catalogue = catalogue;
        placer = new Placer(bench, this, "models", LargestBatch, 0.5f, 6f, 2f, whyNoRoom: WhyNoRoom);
        drawRow = DrawRow;
    }

    public string Title => "Scenery";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Mountain;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "scenery model";

    public IEnumerable<Placeable> Placeables => [];

    public void Draw()
    {
        var whyNot = bench.WhyNoEditing(CapabilityId.Furnishing);
        if (whyNot is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, whyNot, Palette.Caution);
        }

        if (!catalogue.IsReady)
        {
            _ = catalogue.All;
            Kit.EmptyState(FontAwesomeIcon.Hourglass, "Reading the game's zones", "The first time takes about a minute while Phantasmagoria lists every zone's scenery. It's kept for next time.");
            return;
        }

        DrawFilters();
        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("scenery", Columns.ListSize(wide), true))
        {
            if (list)
            {
                DrawList();
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var options = ImRaii.Group();
        DrawChosen();
        placer.Draw(chosen?.Name, whyNot, AddAround, scene => scene with { Furnishings = scene.Furnishings.RemoveAll(item => item.Model.IsScenery) }, bench.Scene.Furnishings.Count(item => item.Model.IsScenery));
    }

    private void DrawFilters()
    {
        var zoneWidth = Kit.Scaled(190f);
        ImGui.SetNextItemWidth(zoneWidth);
        using (var combo = ImRaii.Combo("##zone", zone ?? "Every zone", ImGuiComboFlags.HeightLarge))
        {
            if (combo)
            {
                if (ImGui.Selectable("Every zone", zone is null))
                {
                    zone = null;
                }

                foreach (var each in catalogue.Zones)
                {
                    if (ImGui.Selectable(each, each == zone))
                    {
                        zone = each;
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(Kit.Scaled(150f));
        var sizeIndex = (int)size;
        if (ImGui.Combo("##size", ref sizeIndex, SizeNames, SizeNames.Length))
        {
            size = (ScenerySize)sizeIndex;
        }

        if (size != ScenerySize.Any && catalogue.Measured < 1f)
        {
            Kit.Tip($"Measuring the models: {catalogue.Measured:P0} so far. Any that aren't measured yet are left out.");
        }

        ImGui.SameLine();
        Kit.Search("##scenery-search", "Search by name, such as rock, tree or lamp", ref search, ImGui.GetContentRegionAvail().X - Kit.Scaled(110f));
        var measured = size == ScenerySize.Any ? 0 : (int)(catalogue.Measured * 50);
        var asked = (search.Trim(), zone, size, measured, catalogue.IsReady);
        if (asked != searched)
        {
            searched = asked;
            found = [.. catalogue.Search(asked.Item1, zone, size, MostListed)];
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Kit.Muted(found.Length >= MostListed ? $"{MostListed}+ found" : $"{found.Length} found");
        Kit.Tip($"{catalogue.All.Count} models from {catalogue.Zones.Count} zones");
    }

    private void DrawList()
    {
        if (found.Length == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Search, "Nothing matches", "Try another zone or fewer letters.");
            return;
        }

        RowClip.Draw(found.Length, ImGui.GetFrameHeight(), drawRow);
    }

    private void DrawRow(int index)
    {
        var entry = found[index];
        using var id = ImRaii.PushId(index);
        if (ImGui.Selectable(entry.Name, entry == chosen, ImGuiSelectableFlags.None, new Vector2(0f, ImGui.GetFrameHeight())))
        {
            Choose(entry);
        }

        if (ImGui.IsItemHovered())
        {
            var from = zone is null ? $"From {entry.Zone}" : null;
            var size = catalogue.SizeOf(entry.Path) is { } bounds ? Describe(bounds) : null;
            Kit.Tip(string.Join("\n", new[] { from, size }.OfType<string>()));
        }
    }

    private void Choose(SceneryEntry entry)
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
            Kit.MutedWrapped("Click a model to pick it up, then click in the world to place it. Models from the game's zones don't have collision.");
            return;
        }

        ImGui.TextUnformatted(chosen.Name);
        Kit.Muted(chosen.Zone);
        if (catalogue.SizeOf(chosen.Path) is { } size)
        {
            Kit.Muted(Describe(size));
            if (MathF.Max(size.X, MathF.Max(size.Y, size.Z)) > SceneryCatalogue.LargeYalms)
            {
                Kit.MutedWrapped("This is a big piece, made for a whole zone. Shrink it after you place it, or put it somewhere away from guests.");
            }
        }

        ImGui.Checkbox("Scatter as a patch", ref scattered);
        Kit.Tip("Each copy is nudged off the grid, turned its own way and sized a little differently, for rocks, flowers or rubble.");
    }

    private static string Describe(Vector3 size) => $"About {size.X:0.#} × {size.Z:0.#} yalms, {size.Y:0.#} tall";

    private static string? WhyNoRoom(Scene scene) => SceneBudget.WhyNoRoomFor(scene, furnishings: 1);

    private void AddAround(Vector3 centre, float headingDegrees)
    {
        if (chosen is null)
        {
            return;
        }

        var model = FurnishingModel.Scenery(chosen.Path);
        var facing = new Orientation(headingDegrees, 0f, 0f).ToQuaternion();
        var spots = scattered
            ? ScatterFormation.Around(centre, placer.Count, placer.Spacing, Random.Shared.Next())
            : GridFormation.Around(centre, placer.Count, placer.Spacing).Select(spot => spot with { Rotation = facing });
        var added = spots.Select(spot => new SceneFurnishing(Guid.NewGuid(), model, spot) { Name = chosen.Name }).ToArray();
        if (bench.Apply(scene => scene with { Furnishings = scene.Furnishings.AddRange(added) }))
        {
            bench.Selection.Selected = added[^1].Id;
        }
        else
        {
            bench.Say($"Not added: a scene holds at most {SceneBudget.Furnishings} furnishings and models.", isBad: true);
        }
    }
}
