using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;

namespace Phantasmagoria.Ui.Widgets;

// The host's choice to let the plugin vouch for the houses this character owns, and what Lantern made of the last vouching.
internal sealed class HouseVouching(LanternLink link, IDataManager data)
{
    public const string Explanation =
        "When this is on, the plugin tells Lantern at each login which houses this character owns: personal, free company and shared. "
        + "That is what lets you open a venue at one of them to everyone. A claim lapses after 45 days without a login. Guests never need this.";

    private readonly Dictionary<int, string?> districts = [];

    public void DrawToggle()
    {
        var vouch = link.Settings.VouchForHouses;
        if (ImGui.Checkbox("Vouch for my houses", ref vouch))
        {
            link.VouchForHouses(vouch);
        }
    }

    public void DrawResults()
    {
        if (!link.Settings.VouchForHouses)
        {
            return;
        }

        if (link.Vouched.Count == 0)
        {
            Kit.MutedWrapped(link.CanVouch
                ? "Nothing has been vouched for in this session yet. Houses are read shortly after login; a character that owns no house has nothing to vouch for."
                : "Vouching starts once this plugin is linked and this character is added to your account.");
            return;
        }

        using var table = ImRaii.Table("vouched", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("House", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("What Lantern says", ImGuiTableColumnFlags.WidthStretch, 1.3f);
        ImGui.TableHeadersRow();
        foreach (var estate in link.Vouched)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextWrapped(VouchingPhrases.Address(estate.House, DistrictOf(estate.House)));
            Kit.Muted(VouchingPhrases.Kind(estate));
            ImGui.TableNextColumn();
            using var colour = ImRaii.PushColor(ImGuiCol.Text, estate.IsHeld ? Palette.Good : estate.Outcome == "held_by_another" ? Palette.Muted : Palette.Caution);
            ImGui.TextWrapped(VouchingPhrases.Outcome(estate));
        }
    }

    private string? DistrictOf(HouseAddress house)
    {
        if (!districts.TryGetValue(house.TerritoryType, out var name))
        {
            name = house.TerritoryType > 0
                ? data.GetExcelSheet<TerritoryType>().GetRowOrDefault((uint)house.TerritoryType)?.PlaceName.ValueNullable?.Name.ExtractText()
                : null;
            districts[house.TerritoryType] = name;
        }

        return name;
    }
}
