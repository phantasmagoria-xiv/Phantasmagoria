using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The game's own masks, shown as they look so a host picks by eye.
internal sealed class GoboPicker(ITextureProvider textures)
{
    private const float PreviewSide = 96f;
    private const float TileSide = 64f;
    private string search = string.Empty;

    // Gives the chosen id, 0 for none, or null when nothing was chosen this frame.
    public int? Draw(int current)
    {
        var chosen = GoboCatalogue.Find(current);
        int? picked = null;
        ImGui.SetNextItemWidth(-1f);
        using (var combo = ImRaii.Combo("##gobo", chosen?.Name ?? "None", ImGuiComboFlags.HeightLargest))
        {
            if (combo)
            {
                picked = DrawChoices(current);
            }
        }

        if (chosen is not null)
        {
            Preview(chosen, Kit.Scaled(PreviewSide));
        }

        return picked;
    }

    private int? DrawChoices(int current)
    {
        Kit.Search("##gobo-search", "Search patterns", ref search, -1f);
        if (ImGui.Selectable("None", current == 0))
        {
            return 0;
        }

        var side = Kit.Scaled(TileSide);
        var perRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + ImGui.GetStyle().ItemSpacing.X) / (side + ImGui.GetStyle().ItemSpacing.X)));
        var shown = 0;
        int? picked = null;
        foreach (var gobo in GoboCatalogue.All.Where(gobo => gobo.Name.Contains(search, StringComparison.OrdinalIgnoreCase)))
        {
            if (shown++ % perRow != 0)
            {
                ImGui.SameLine();
            }

            using var id = ImRaii.PushId(gobo.Id);
            var wrap = textures.GetFromGame(gobo.TexturePath).GetWrapOrEmpty();
            using (ImRaii.PushColor(ImGuiCol.Button, ImGui.GetColorU32(ImGuiCol.ButtonActive), gobo.Id == current))
            {
                if (ImGui.ImageButton(wrap.Handle, new Vector2(side, side)))
                {
                    picked = gobo.Id;
                }
            }

            Kit.Tip(gobo.Name);
        }

        return picked;
    }

    private void Preview(Gobo gobo, float side)
    {
        var wrap = textures.GetFromGame(gobo.TexturePath).GetWrapOrEmpty();
        ImGui.Image(wrap.Handle, new Vector2(side, side));
    }
}
