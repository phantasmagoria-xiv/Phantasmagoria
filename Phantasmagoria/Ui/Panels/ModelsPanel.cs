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

// The group's own models, uploaded here or on the website as .glb files, and those kept on the group's shelf and the
// player's own from the workshop: placed like any furnishing, painted with the picture that came with them until the host
// picks another.
internal sealed class ModelsPanel : IStudioPanel, IPlaceableSource
{
    private readonly Workbench bench;
    private const float TileSide = 84f;

    private readonly ModelCache models;
    private readonly WorkshopCache workshop;
    private readonly ModelPortraits portraits;
    private readonly Func<Guid?> troupeHere;
    private readonly Action<string> openOnTheWebsite;
    private readonly Func<string?> whyNoModels;
    private readonly AssetUploader uploader;
    private readonly Action<Guid> picturesChanged;
    private readonly Placer placer;
    private readonly LibrarySources sources = new("model-sources", "models");

    private readonly Dictionary<string, string> sizes = [];

    private GroupModel? chosen;
    private string search = string.Empty;
    private string? arriving;

    public ModelsPanel(Workbench bench, ModelCache models, WorkshopCache workshop, ModelPortraits portraits, Func<Guid?> troupeHere, Action<string> openOnTheWebsite, Func<string?> whyNoModels, AssetUploader uploader, Action<Guid> picturesChanged)
    {
        this.bench = bench;
        this.models = models;
        this.workshop = workshop;
        this.portraits = portraits;
        this.troupeHere = troupeHere;
        this.openOnTheWebsite = openOnTheWebsite;
        this.whyNoModels = whyNoModels;
        this.uploader = uploader;
        this.picturesChanged = picturesChanged;
        placer = new Placer(bench, this, "models", 9, 0.5f, 10f, 2f, whyNoRoom: scene => SceneBudget.WhyNoRoomFor(scene, furnishings: placer!.Count));
    }

    public string Title => "Models";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Cube;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "model";

    public IEnumerable<Placeable> Placeables =>
        (troupeHere() is { } troupe ? models.LibraryOf(troupe) : workshop.MyModels).Select(each => new Placeable(each.Name, () => Choose(each)));

    // A model from the workshop, chosen to place as soon as it is picked in the Workshop panel.
    public void Take(GroupModel model)
    {
        sources.Show(LibrarySource.MyShelf);
        Choose(model);
    }

    public void Draw()
    {
        uploader.DrawEveryFrame();
        if (whyNoModels() is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, whyNot, Palette.Caution);
        }

        sources.Draw();
        var troupe = troupeHere();
        var library = sources.Chosen switch
        {
            LibrarySource.MyShelf => workshop.MyModels,
            LibrarySource.GroupShelf when troupe is not null => workshop.GroupModels,
            LibrarySource.TheGroups when troupe is { } group => models.OwnOf(group),
            _ => [],
        };
        if (sources.DrawWhyNothing(troupe, library.Count))
        {
            return;
        }

        if (arriving is { } digest && library.FirstOrDefault(each => each.Digest == digest) is { } uploaded)
        {
            (chosen, arriving) = (uploaded, null);
        }

        if (library.Count == 0 && troupe is { } empty)
        {
            Kit.EmptyState(FontAwesomeIcon.Cubes, "No models yet", "Upload a .glb model below.");
            DrawUploading(empty, ImGuiTreeNodeFlags.DefaultOpen);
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
        }
        else
        {
            ImGui.TextWrapped(chosen.Name);
            Kit.Muted(Describe(chosen));
            placer.Draw(chosen.Name, WhyNot(), AddAround, scene => scene with { Furnishings = scene.Furnishings.RemoveAll(item => item.Model.IsMade) }, bench.Scene.Furnishings.Count(item => item.Model.IsMade));
            if (troupe is { } holder && sources.Chosen == LibrarySource.TheGroups && models.IsTheGroupsOwn(chosen.Digest))
            {
                var removing = chosen;
                uploader.DrawRemove(holder, removing.Digest, removing.Name, () => Removed(holder, removing));
            }
        }

        if (troupe is { } owner && sources.Chosen == LibrarySource.TheGroups)
        {
            ImGui.Spacing();
            DrawUploading(owner, ImGuiTreeNodeFlags.None);
        }
    }

    private void DrawUploading(Guid troupe, ImGuiTreeNodeFlags open)
    {
        if (ImGui.CollapsingHeader("Upload a model", open))
        {
            uploader.Draw(troupe, models.CountOf(troupe), kept => Uploaded(troupe, kept));
        }

        if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Manage on the website", "Also shares models in the workshop."))
        {
            openOnTheWebsite($"groups/{troupe}/models");
        }
    }

    // Picked once it shows up in the list, which Lantern is asked for again now. Its painted picture joins the pictures.
    private void Uploaded(Guid troupe, UploadedAsset kept)
    {
        arriving = kept.Digest;
        models.Refresh(troupe);
        if (kept.Picture is not null)
        {
            picturesChanged(troupe);
        }
    }

    private void Removed(Guid troupe, GroupModel model)
    {
        if (chosen == model)
        {
            chosen = null;
        }

        models.Refresh(troupe);
        bench.Say($"Removed {model.Name} from the group.");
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
