using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The group's own models, uploaded on the website as .glb files: placed like any furnishing, painted with the picture
// that came with them until the host picks another.
internal sealed class ModelsPanel : IStudioPanel, IPlaceableSource
{
    private readonly Workbench bench;
    private const float TileSide = 84f;

    private readonly ModelCache models;
    private readonly ModelPortraits portraits;
    private readonly Func<Guid?> troupeHere;
    private readonly Action<string> openOnTheWebsite;
    private readonly Func<string?> whyNoModels;
    private readonly Placer placer;

    private readonly Dictionary<string, string> sizes = [];

    private GroupModel? chosen;
    private string search = string.Empty;

    public ModelsPanel(Workbench bench, ModelCache models, ModelPortraits portraits, Func<Guid?> troupeHere, Action<string> openOnTheWebsite, Func<string?> whyNoModels)
    {
        this.bench = bench;
        this.models = models;
        this.portraits = portraits;
        this.troupeHere = troupeHere;
        this.openOnTheWebsite = openOnTheWebsite;
        this.whyNoModels = whyNoModels;
        placer = new Placer(bench, this, "models", 9, 0.5f, 10f, 2f, whyNoRoom: scene => SceneBudget.WhyNoRoomFor(scene, furnishings: placer!.Count));
    }

    public string Title => "Models";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Cube;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "model";

    public IEnumerable<Placeable> Placeables => troupeHere() is { } troupe ? models.LibraryOf(troupe).Select(each => new Placeable(each.Name, () => Choose(each))) : [];

    public void Draw()
    {
        if (troupeHere() is not { } troupe)
        {
            Kit.EmptyState(FontAwesomeIcon.MapMarkerAlt, "Stand in one of your group's venues", "Models belong to a group. They show up here when you're in one of its venues.");
            return;
        }

        var library = models.LibraryOf(troupe);
        if (ImGui.Button("Upload on the website"))
        {
            openOnTheWebsite($"groups/{troupe}/models");
        }

        Kit.Tip("You upload and remove models on the group's Models page. They show up here within a minute.");
        if (whyNoModels() is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, whyNot, Palette.Caution);
        }

        if (library.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Cubes, "No models yet", "Upload a .glb model on the group's Models page.");
            return;
        }

        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("models", Columns.ListSize(wide), true))
        {
            if (list)
            {
                ImGui.SetNextItemWidth(-1);
                ImGui.InputTextWithHint("##search", "Search models", ref search, 60);
                DrawTiles([.. library.Where(each => each.Name.Contains(search, StringComparison.OrdinalIgnoreCase))]);
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var options = ImRaii.Group();
        if (chosen is null)
        {
            Kit.MutedWrapped("Click a model, then click in the world.");
            return;
        }

        ImGui.TextUnformatted(chosen.Name);
        Kit.Muted(Describe(chosen));
        placer.Draw(chosen.Name, WhyNot(), AddAround, scene => scene with { Furnishings = scene.Furnishings.RemoveAll(item => item.Model.IsMade) }, bench.Scene.Furnishings.Count(item => item.Model.IsMade));
    }

    private void DrawTiles(IReadOnlyList<GroupModel> shown)
    {
        var side = Kit.Scaled(TileSide);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var perRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + spacing) / (side + spacing + (ImGui.GetStyle().FramePadding.X * 2))));
        for (var index = 0; index < shown.Count; index++)
        {
            var model = shown[index];
            if (index % perRow != 0)
            {
                ImGui.SameLine();
            }

            using var id = ImRaii.PushId(model.Digest);
            using (ImRaii.PushColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive), model == chosen))
            {
                var clicked = portraits.Of(model) is { } portrait
                    ? ImGui.ImageButton(portrait.Handle, new Vector2(side))
                    : ImGui.Button("…", new Vector2(side + (ImGui.GetStyle().FramePadding.X * 2)));
                if (clicked)
                {
                    Choose(model);
                }
            }

            Kit.Tip($"{model.Name}\n{Describe(model)}");
        }
    }

    private string Describe(GroupModel model) =>
        $"{model.Triangles:N0} triangles{(model.Frames > 1 ? $", {model.Frames}-shape loop" : string.Empty)}{(model.Picture is null ? string.Empty : ", painted")}{(SizeOf(model) is { } size ? $"\n{size}" : string.Empty)}";

    // Known once the model has arrived. Measured once, since a model holds many thousand points.
    private string? SizeOf(GroupModel model)
    {
        if (!sizes.TryGetValue(model.Digest, out var size) && models.ShapeOf(model.Digest) is { } shape)
        {
            sizes[model.Digest] = size = shape.DescribeSize();
        }

        return size;
    }

    private string? WhyNot() => bench.WhyNoEditing(CapabilityId.Furnishing) ?? whyNoModels();

    private void Choose(GroupModel model)
    {
        chosen = model;
        if (WhyNot() is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(new Brush(this, model.Name, AddAround, scene => SceneBudget.WhyNoRoomFor(scene, furnishings: 1)));
    }

    private void AddAround(Vector3 ground, float headingDegrees)
    {
        if (chosen is null)
        {
            return;
        }

        var side = (int)Math.Ceiling(Math.Sqrt(placer.Count));
        var turned = new Orientation(headingDegrees, 0f, 0f).ToQuaternion();
        var added = Enumerable.Range(0, placer.Count)
            .Select(index =>
            {
                var offset = new Vector3((index % side) - ((side - 1) / 2f), 0f, (index / side) - ((side - 1) / 2f)) * placer.Spacing;
                var standing = new Placement(ground + Vector3.Transform(offset, turned), turned, Vector3.One);
                return new SceneFurnishing(Guid.NewGuid(), FurnishingModel.Made(chosen.Digest, chosen.Picture), standing) { Name = chosen.Name };
            })
            .ToList();
        if (bench.Apply(scene => scene with { Furnishings = scene.Furnishings.AddRange(added) }))
        {
            bench.Selection.Selected = added[0].Id;
        }
        else
        {
            bench.Say(SceneBudget.NoRoomForFurnishings, isBad: true);
        }
    }
}
