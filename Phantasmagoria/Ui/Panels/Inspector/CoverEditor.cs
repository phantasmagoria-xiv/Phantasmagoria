using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Assets;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// A group picture on a housing item, over the surface the host picks by how it looks. A poster's picture swapped. Or
// what paints one of the group's models, and its tint.
internal sealed class CoverEditor(Workbench bench, ITextureProvider textures, PictureCache pictures, CoveredItems covered, Func<Guid?> troupeHere)
{
    private const float SurfaceSide = 56f;
    private const double TintRestsAfter = 0.4;

    private (Guid Item, Vector3 Colour, double At)? pendingTint;

    public bool Takes(SelectionFacts facts) => facts.IsSingle && Chosen() is { } item && (item.Model.IsHousingItem || item.Model.IsPoster || item.Model.IsMade);

    public void Draw()
    {
        if (Chosen() is not { } item)
        {
            return;
        }

        if (troupeHere() is not { } troupe)
        {
            Kit.MutedWrapped("Pictures belong to a group, so you can choose them once you're in one of its venues.");
            return;
        }

        if (item.Model.IsHousingItem && covered.WhyNot is { } whyNot)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, whyNot, Palette.Caution);
        }

        var library = pictures.LibraryOf(troupe);
        var current = library.FirstOrDefault(picture => picture.Digest == item.Model.Picture);
        ImGui.SetNextItemWidth(-1);
        using (var combo = ImRaii.Combo("##cover", current?.Name ?? (item.Model.Picture is null ? "None" : "A picture not in this group")))
        {
            if (combo)
            {
                if (!item.Model.IsPoster && ImGui.Selectable("None", item.Model.Picture is null))
                {
                    Apply(item, null, 0);
                }

                foreach (var picture in library)
                {
                    if (ImGui.Selectable(picture.Name, picture.Digest == item.Model.Picture))
                    {
                        Apply(item, picture.Digest, item.Model.IsCovered ? item.Model.Surface : FirstSurface(item.Model));
                    }
                }
            }
        }

        Kit.Tip(item.Model.IsPoster
            ? null
            : item.Model.IsMade
            ? "The picture painted over this model by its texture coordinates. With none, it's plain white, ready to tint."
            : "A picture from your group's library over one surface of this item. Only you and guests who allow uploaded pictures see it; everyone else sees the item as it is.");
        if (item.Model.IsCovered)
        {
            DrawSurfaces(item);
        }

        if (item.Model.IsMade)
        {
            DrawTint(item);
        }
    }

    private void DrawTint(SceneFurnishing item)
    {
        var tinted = item.Model.Tint is not null;
        if (ImGui.Checkbox("Tint", ref tinted))
        {
            Tinted(item, tinted ? 0xFFFFFFu : null);
        }

        Kit.Tip("Multiplies the model's colours, as dye does: white leaves the picture as it is.");
        if (item.Model.Tint is not { } tint)
        {
            return;
        }

        // Each tint is its own material file, so a colour is taken once the picker rests rather than at every step of a drag.
        ImGui.SameLine();
        var colour = pendingTint is { } pending && pending.Item == item.Id ? pending.Colour : new Vector3((tint >> 16) & 0xFF, (tint >> 8) & 0xFF, tint & 0xFF) / 255f;
        if (ImGui.ColorEdit3("##tint", ref colour, ImGuiColorEditFlags.NoInputs))
        {
            pendingTint = (item.Id, colour, ImGui.GetTime());
        }

        if (pendingTint is { } waiting && waiting.Item == item.Id && ImGui.GetTime() - waiting.At > TintRestsAfter)
        {
            pendingTint = null;
            var rgb = Vector3.Clamp(waiting.Colour, Vector3.Zero, Vector3.One) * 255f;
            Tinted(item, ((uint)MathF.Round(rgb.X) << 16) | ((uint)MathF.Round(rgb.Y) << 8) | (uint)MathF.Round(rgb.Z));
        }
    }

    private void Tinted(SceneFurnishing item, uint? tint)
    {
        if (tint != item.Model.Tint)
        {
            bench.Apply(scene => scene with { Furnishings = scene.Furnishings.Replace(item, item with { Model = item.Model with { Tint = tint } }) });
        }
    }

    private void DrawSurfaces(SceneFurnishing item)
    {
        var surfaces = covered.SurfacesOf(item.Model);
        if (surfaces.Count == 0)
        {
            Kit.MutedWrapped("No surface here can take a picture.");
            return;
        }

        Kit.Muted("Surface");
        Kit.Tip("Each square is part of the item as the game paints it. The picture replaces the one you pick, stretched to the shape that part was painted for.");
        var side = Kit.Scaled(SurfaceSide);
        var perRow = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / (side + (ImGui.GetStyle().ItemSpacing.X * 2))));
        for (var index = 0; index < surfaces.Count; index++)
        {
            var surface = surfaces[index];
            if (index % perRow != 0)
            {
                ImGui.SameLine();
            }

            using var id = ImRaii.PushId(surface.Index);
            using (ImRaii.PushColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive), surface.Index == item.Model.Surface))
            {
                var clicked = textures.GetFromGame(surface.ColourTexture).GetWrapOrDefault() is { } wrap
                    ? ImGui.ImageButton(wrap.Handle, new Vector2(side))
                    : ImGui.Button($"{surface.Index + 1}", new Vector2(side));
                if (clicked)
                {
                    Apply(item, item.Model.Picture, surface.Index);
                }
            }

            Kit.Tip(Path.GetFileNameWithoutExtension(surface.MaterialPath));
        }
    }

    private int FirstSurface(FurnishingModel model) => covered.SurfacesOf(model) is [var first, ..] ? first.Index : 0;

    private void Apply(SceneFurnishing item, string? picture, int surface)
    {
        var model = item.Model.IsPoster ? item.Model with { Picture = picture ?? item.Model.Picture } : item.Model.IsMade ? item.Model with { Picture = picture } : item.Model.Covered(picture, surface);
        if (model != item.Model)
        {
            bench.Apply(scene => scene with { Furnishings = scene.Furnishings.Replace(item, item with { Model = model }) });
        }
    }

    private SceneFurnishing? Chosen() =>
        bench.Selection.Selected is { } id ? bench.Scene.Furnishings.Find(furnishing => furnishing.Id == id) : null;
}
