using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Ui.Studio.Chrome;

namespace Phantasmagoria.Ui.Studio;

// The studio's bottom row, read left to right: is it saved here, what do guests see, and how full is the stage.
// The row only decides whether the budgets fit in words. Both halves are drawn by the pieces both layouts use.
internal sealed class StatusBar(StandingLine standing, BudgetGauges budgets)
{
    public static float Height => ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2f;

    public void Draw()
    {
        var gauges = budgets.Gauges();
        var mix = budgets.Mix();
        var worded = BudgetGauges.WidthInWords(gauges, mix);
        var inWords = worded <= ImGui.GetContentRegionAvail().X * 0.6f;

        using var table = ImRaii.Table("status", 2, ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("standing", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("budgets", ImGuiTableColumnFlags.WidthFixed, inWords ? worded : BudgetGauges.WidthAsMeters(gauges));
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        standing.Draw();
        ImGui.TableNextColumn();
        budgets.Draw(gauges, inWords ? mix : [], inWords);
    }
}
