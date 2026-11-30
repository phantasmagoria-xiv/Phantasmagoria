using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

internal enum PictureUse
{
    Poster,
    Projected,
}

// The group's own pictures, uploaded here or on the website, and those kept on the group's shelf and the player's own
// from the workshop: hung as posters and signs, or thrown onto the floor by a spot light.
internal sealed class PicturesPanel : IStudioPanel, IPlaceableSource
{
    private const float TileSide = 84f;
    private const float ProjectorCone = 50f;

    private readonly Workbench bench;
    private readonly ITextureProvider textures;
    private readonly PictureCache pictures;
    private readonly WorkshopCache workshop;
    private readonly Func<Guid?> troupeHere;
    private readonly Action<string> openOnTheWebsite;
    private readonly Func<string?> whyNoPosters;
    private readonly AssetUploader uploader;
    private readonly Placer placer;
    private readonly LibrarySources sources = new("picture-sources", "pictures");

    private GroupPicture? chosen;
    private PictureUse use = PictureUse.Poster;
    private float size = 2f;
    private string? arriving;

    public PicturesPanel(Workbench bench, ITextureProvider textures, PictureCache pictures, WorkshopCache workshop, Func<Guid?> troupeHere, Action<string> openOnTheWebsite, Func<string?> whyNoPosters, AssetUploader uploader)
    {
        this.bench = bench;
        this.textures = textures;
        this.pictures = pictures;
        this.workshop = workshop;
        this.troupeHere = troupeHere;
        this.openOnTheWebsite = openOnTheWebsite;
        this.whyNoPosters = whyNoPosters;
        this.uploader = uploader;
        placer = new Placer(bench, this, "pictures", 1, 0.5f, 6f, 2f, whyNoRoom: WhyNoRoom);
    }

    public string Title => "Pictures";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Image;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "picture";

    public IEnumerable<Placeable> Placeables =>
        (troupeHere() is { } troupe ? pictures.LibraryOf(troupe) : workshop.MyPictures).Select(each => new Placeable(each.Name, () => Choose(each)));

    // A picture from the workshop, chosen to place as soon as it is picked in the Workshop panel.
    public void Take(GroupPicture picture)
    {
        sources.Show(LibrarySource.MyShelf);
        Choose(picture);
    }

    public void Draw()
    {
        uploader.DrawEveryFrame();
        sources.Draw();
        var troupe = troupeHere();
        var library = sources.Chosen switch
        {
            LibrarySource.MyShelf => workshop.MyPictures,
            LibrarySource.GroupShelf when troupe is not null => workshop.GroupPictures,
            LibrarySource.TheGroups when troupe is { } group => pictures.OwnOf(group),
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
            Kit.EmptyState(FontAwesomeIcon.Images, "No pictures yet", "Upload a PNG, JPEG, WebP or GIF below.");
            DrawUploading(empty, ImGuiTreeNodeFlags.DefaultOpen);
            return;
        }

        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("pictures", Columns.ListSize(wide), true))
        {
            if (list)
            {
                DrawTiles(library);
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var options = ImRaii.Group();
        DrawChosen();
        if (troupe is not { } owner || sources.Chosen != LibrarySource.TheGroups)
        {
            return;
        }

        if (chosen is { } shown && pictures.IsTheGroupsOwn(shown.Digest))
        {
            uploader.DrawRemove(owner, shown.Digest, shown.Name, () => Removed(owner, shown));
        }

        ImGui.Spacing();
        DrawUploading(owner, ImGuiTreeNodeFlags.None);
    }

    private void DrawUploading(Guid troupe, ImGuiTreeNodeFlags open)
    {
        if (ImGui.CollapsingHeader("Upload a picture", open))
        {
            uploader.Draw(troupe, pictures.CountOf(troupe), kept => Uploaded(troupe, kept));
        }

        if (Kit.IconTextButton(FontAwesomeIcon.ExternalLinkAlt, "Manage on the website", "Also shares pictures in the workshop."))
        {
            openOnTheWebsite($"groups/{troupe}/pictures");
        }
    }

    // Picked once it shows up in the list, which Lantern is asked for again now.
    private void Uploaded(Guid troupe, UploadedAsset kept)
    {
        arriving = kept.Digest;
        pictures.Refresh(troupe);
    }

    private void Removed(Guid troupe, GroupPicture picture)
    {
        if (chosen == picture)
        {
            chosen = null;
        }

        pictures.Refresh(troupe);
        bench.Say($"Removed {picture.Name} from the group.");
    }

    private void DrawTiles(IReadOnlyList<GroupPicture> library)
    {
        var side = Kit.Scaled(TileSide);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var perRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + spacing) / (side + spacing + (ImGui.GetStyle().FramePadding.X * 2))));
        for (var index = 0; index < library.Count; index++)
        {
            var picture = library[index];
            if (index % perRow != 0)
            {
                ImGui.SameLine();
            }

            using var id = ImRaii.PushId(picture.Digest);
            using (ImRaii.PushColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive), picture == chosen))
            {
                var clicked = Wrap(picture.Digest) is { } wrap
                    ? ImGui.ImageButton(wrap.Handle, new Vector2(side), Corners(picture.Digest).Uv0, Corners(picture.Digest).Uv1)
                    : ImGui.Button("…", new Vector2(side + (ImGui.GetStyle().FramePadding.X * 2)));
                if (clicked)
                {
                    Choose(picture);
                }
            }

            Kit.Tip(picture.Frames > 1 ? $"{picture.Name}\nMoving, {picture.Frames} frames" : picture.Name);
        }
    }

    private void DrawChosen()
    {
        if (chosen is null)
        {
            Kit.MutedWrapped("Click a picture, then click in the world.");
            return;
        }

        ImGui.TextWrapped(chosen.Name);
        Kit.Muted($"{chosen.Width} × {chosen.Height}{(chosen.Frames > 1 ? $", moving, {chosen.Frames} frames" : string.Empty)}");

        var posters = whyNoPosters();
        if (ImGui.RadioButton("Poster", use == PictureUse.Poster))
        {
            use = PictureUse.Poster;
        }

        Kit.Tip("A flat picture. Turn it to hang it on a wall.");
        Kit.NextInRow(ImGui.GetFrameHeight() + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize("Spot light").X);
        if (ImGui.RadioButton("Spot light", use == PictureUse.Projected))
        {
            use = PictureUse.Projected;
        }

        Kit.Tip("Shines the picture onto the floor from above.");
        if (use == PictureUse.Poster && posters is not null)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, posters, Palette.Caution);
        }

        ImGui.SetNextItemWidth(Kit.Room(Kit.Scaled(160f) + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize("Size").X) - ImGui.GetStyle().ItemInnerSpacing.X - ImGui.CalcTextSize("Size").X);
        ImGui.SliderFloat("Size"
, ref size, 0.5f, 12f, "%.1f yalms");
        Kit.Tip(use == PictureUse.Poster ? "Width. Height follows the picture." : "Width on the floor.");
        placer.Draw(chosen.Name, WhyNot(), AddAround, WithoutPictures, bench.Scene.Furnishings.Count(item => item.Model.IsPoster) + bench.Scene.Lights.Count(light => light.Picture is not null));
    }

    // Posters go, and lights that showed a picture are taken away with them, since a picture was all they were for.
    private static Scene WithoutPictures(Scene scene) => scene with
    {
        Furnishings = scene.Furnishings.RemoveAll(item => item.Model.IsPoster),
        Lights = scene.Lights.RemoveAll(light => light.Picture is not null),
    };

    private string? WhyNot() => use == PictureUse.Poster
        ? bench.WhyNoEditing(CapabilityId.Furnishing) ?? whyNoPosters()
        : bench.WhyNoEditing(CapabilityId.Light);

    private void Choose(GroupPicture picture)
    {
        chosen = picture;
        if (WhyNot() is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(new Brush(this, picture.Name, AddAround, WhyNoRoom));
    }

    private string? WhyNoRoom(Scene scene) => use == PictureUse.Poster ? bench.Room.WhyNoRoomFor(scene, furnishings: 1) : bench.Room.WhyNoRoomFor(scene, lights: 1);

    private void AddAround(Vector3 ground, float headingDegrees)
    {
        if (chosen is null)
        {
            return;
        }

        if (use == PictureUse.Poster)
        {
            var aspect = chosen.Height / (float)Math.Max(1, chosen.Width);
            var standing = new Placement(ground, new Orientation(headingDegrees, 0f, 0f).ToQuaternion(), new Vector3(size, size * aspect, 1f));
            var poster = new SceneFurnishing(Guid.NewGuid(), FurnishingModel.Poster(chosen.Digest), standing) { Name = chosen.Name };
            Added(bench.Apply(scene => scene with { Furnishings = scene.Furnishings.Add(poster) }), poster.Id, $"{bench.Room.Holder} holds at most {bench.Room.Furnishings} furnishings, pictures and models included");
            return;
        }

        var height = size / 2f / MathF.Tan(ProjectorCone * MathF.PI / 360f);
        var look = new LightLook(Vector3.One, Intensity: 30f, Range: height * 1.6f, FalloffFactor: 1f, ConeAngleDegrees: ProjectorCone);
        var light = new SceneLight(Guid.NewGuid(), LightShape.Spot, look, ground + new Vector3(0f, height, 0f)) { Picture = chosen.Digest, Name = chosen.Name };
        Added(bench.Apply(scene => scene with { Lights = scene.Lights.Add(light) }), light.Id, $"{bench.Room.Holder} holds at most {bench.Room.Lights} lights");
    }

    private void Added(bool applied, Guid id, string limit)
    {
        if (applied)
        {
            bench.Selection.Selected = id;
        }
        else
        {
            bench.Say($"Not added: {limit}.", isBad: true);
        }
    }

    private IDalamudTextureWrap? Wrap(string digest) =>
        pictures.PathOf(digest) is { } path ? textures.GetFromFile(path).GetWrapOrDefault() : null;

    private (Vector2 Uv0, Vector2 Uv1) Corners(string digest)
    {
        if (pictures.SheetOf(digest) is not { } sheet)
        {
            return (Vector2.Zero, Vector2.One);
        }

        var (u0, v0, u1, v1) = sheet.Corners(sheet.FrameAt(ImGui.GetTime()));
        return (new Vector2(u0, v0), new Vector2(u1, v1));
    }
}
