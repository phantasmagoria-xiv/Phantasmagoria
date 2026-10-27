using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// The game's dyes for housing items, shown in their colours so a host picks by eye.
internal sealed class DyePicker(FurnishingCatalogue catalogue)
{
    private const float ListWidth = 300f;
    private string search = string.Empty;

    public bool CanBeDyed(FurnishingModel model) => catalogue.CanBeDyed(model);

    // Gives the dye chosen this frame, or null when nothing was.
    public int? Draw(int dye, bool mixed)
    {
        var chosen = mixed ? null : catalogue.DyeOf(dye);
        if (chosen is not null)
        {
            ImGui.ColorButton("##dye-shown", chosen.Colour, ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop, new Vector2(ImGui.GetFrameHeight()));
            ImGui.SameLine();
        }

        ImGui.SetNextItemWidth(-1f);
        using var combo = ImRaii.Combo("##dye", mixed ? "Mixed" : chosen?.Name ?? "None", ImGuiComboFlags.HeightLarge);
        return combo ? DrawChoices(mixed ? null : dye) : null;
    }

    private int? DrawChoices(int? dye)
    {
        Kit.Search("##dye-search", "Search dyes", ref search, Kit.Scaled(ListWidth));
        if (ImGui.Selectable("None", dye == FurnishingDye.None))
        {
            return FurnishingDye.None;
        }

        int? picked = null;
        var side = ImGui.GetFrameHeight();
        var canvas = ImGui.GetWindowDrawList();
        var first = true;
        foreach (var each in catalogue.Dyes.Where(each => each.Name.Contains(search, StringComparison.OrdinalIgnoreCase)))
        {
            if (!first)
            {
                Kit.NextInRow(side);
            }

            first = false;
            var corner = ImGui.GetCursorScreenPos();
            if (ImGui.ColorButton($"##dye {each.Id}", each.Colour, ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop, new Vector2(side)))
            {
                picked = each.Id;
            }

            Kit.Tip(each.Name);
            if (each.Id == dye)
            {
                canvas.AddRect(corner, corner + new Vector2(side), Palette.Packed(Palette.Text), ImGui.GetStyle().FrameRounding, ImDrawFlags.None, Kit.Scaled(2f));
            }
        }

        if (first)
        {
            Kit.MutedWrapped("No dye has that name.");
        }

        return picked;
    }
}
