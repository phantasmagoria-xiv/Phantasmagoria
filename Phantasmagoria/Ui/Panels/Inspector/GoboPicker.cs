using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

internal sealed record PatternChoice(int Gobo, string? Picture);

// The game's own masks and the group's uploaded pictures, shown as they look so a host picks by eye.
internal sealed class GoboPicker(ITextureProvider textures, PictureCache pictures, Func<Guid?> troupeHere)
{
    private const float PreviewSide = 96f;
    private const float TileSide = 64f;
    private string search = string.Empty;

    // Gives what was chosen this frame, or null when nothing was.
    public PatternChoice? Draw(int gobo, string? picture)
    {
        var chosen = GoboCatalogue.Find(gobo);
        var library = troupeHere() is { } troupe ? pictures.LibraryOf(troupe) : [];
        var label = picture is null ? chosen?.Name ?? "None" : library.FirstOrDefault(each => each.Digest == picture)?.Name ?? "A group picture";
        PatternChoice? picked = null;
        ImGui.SetNextItemWidth(-1f);
        using (var combo = ImRaii.Combo("##gobo", label, ImGuiComboFlags.HeightLargest))
        {
            if (combo)
            {
                picked = DrawChoices(gobo, picture, library);
            }
        }

        var preview = picture is not null ? PictureWrap(picture) : chosen is not null ? GameWrap(chosen) : null;
        if (preview is not null)
        {
            var sheet = picture is null ? null : pictures.SheetOf(picture);
            var (uv0, uv1) = Corners(sheet, sheet?.FrameAt(ImGui.GetTime()) ?? 0);
            ImGui.Image(preview.Handle, new Vector2(Kit.Scaled(PreviewSide)), uv0, uv1);
            if (sheet is not null)
            {
                Kit.Muted($"Moving, {sheet.Frames} frames over {sheet.LengthMs / 1000f:0.#} s");
            }
        }

        return picked;
    }

    private PatternChoice? DrawChoices(int gobo, string? picture, IReadOnlyList<Core.Lantern.GroupPicture> library)
    {
        Kit.Search("##gobo-search", "Search patterns", ref search, -1f);
        if (ImGui.Selectable("None", gobo == 0 && picture is null))
        {
            return new PatternChoice(0, null);
        }

        PatternChoice? picked = null;
        var shownPictures = library.Where(each => each.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        if (shownPictures.Count > 0)
        {
            Kit.Heading("Your group's pictures");
            Tiles(shownPictures, each => each.Digest.GetHashCode(), each => PictureWrap(each.Digest), each => each.Digest == picture, NameOf, each => picked = new PatternChoice(0, each.Digest), each => Corners(pictures.SheetOf(each.Digest), 0));
            Kit.Heading("Game patterns");
        }

        var games = GoboCatalogue.All.Where(each => each.Name.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        Tiles(games, each => each.Id, GameWrap, each => picture is null && each.Id == gobo, each => each.Name, each => picked = new PatternChoice(each.Id, null));
        return picked;
    }

    private static string NameOf(Core.Lantern.GroupPicture picture) => picture.Frames > 1 ? $"{picture.Name}\nMoving, {picture.Frames} frames" : picture.Name;

    private static (Vector2 Uv0, Vector2 Uv1) Corners(PictureSheet? sheet, int frame)
    {
        if (sheet is null)
        {
            return (Vector2.Zero, Vector2.One);
        }

        var (u0, v0, u1, v1) = sheet.Corners(frame);
        return (new Vector2(u0, v0), new Vector2(u1, v1));
    }

    private static void Tiles<T>(IReadOnlyList<T> items, Func<T, int> idOf, Func<T, IDalamudTextureWrap?> wrapOf, Func<T, bool> isCurrent, Func<T, string> nameOf, Action<T> pick, Func<T, (Vector2 Uv0, Vector2 Uv1)>? cornersOf = null)
    {
        var side = Kit.Scaled(TileSide);
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var perRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + spacing) / (side + spacing)));
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (index % perRow != 0)
            {
                ImGui.SameLine();
            }

            using var id = ImRaii.PushId(idOf(item));
            using (ImRaii.PushColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive), isCurrent(item)))
            {
                var (uv0, uv1) = cornersOf?.Invoke(item) ?? (Vector2.Zero, Vector2.One);
                var clicked = wrapOf(item) is { } wrap
                    ? ImGui.ImageButton(wrap.Handle, new Vector2(side, side), uv0, uv1)
                    : ImGui.Button("…", new Vector2(side + (ImGui.GetStyle().FramePadding.X * 2), side + (ImGui.GetStyle().FramePadding.Y * 2)));
                if (clicked)
                {
                    pick(item);
                }
            }

            Kit.Tip(nameOf(item));
        }
    }

    private IDalamudTextureWrap GameWrap(Gobo gobo) => textures.GetFromGame(gobo.TexturePath).GetWrapOrEmpty();

    private IDalamudTextureWrap? PictureWrap(string digest) =>
        pictures.PathOf(digest) is { } path ? textures.GetFromFile(path).GetWrapOrDefault() : null;
}
