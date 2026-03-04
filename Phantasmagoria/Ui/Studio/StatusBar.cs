using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Safety;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Safety;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio;

internal sealed class StatusBar(Workbench bench, TableauSharing sharing, LiveStateController liveState)
{
    public static float Height => ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2f;

    public void Draw()
    {
        using var table = ImRaii.Table("status", 2, ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("standing", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("budgets", ImGuiTableColumnFlags.WidthFixed, Meter.Width * 3f + ImGui.GetStyle().ItemSpacing.X * 2f);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        DrawStanding();
        ImGui.TableNextColumn();
        DrawBudgets(bench.Scene);
    }

    private void DrawStanding()
    {
        ImGui.AlignTextToFramePadding();
        if (bench.Stage is not { } stage)
        {
            Kit.Muted("No stage here");
            return;
        }

        if (liveState.SuspendReasons != SuspendReasons.None)
        {
            ImGui.TextColored(Palette.Caution, $"Suspended: {liveState.SuspendReasons}");
            Kit.Tip("Nothing of Phantasmagoria is shown while this lasts. Your scene is kept.");
            Dot();
        }

        ImGui.TextUnformatted(sharing.Stage is { } shared ? $"{shared.VenueName} · {StageTitle.Of(stage.Location)}" : StageTitle.Of(stage.Location));
        Dot();
        DrawLine();
        Dot();
        Kit.Muted(bench.HasUnsavedChanges ? "Saving…" : "Saved");

        if (bench.Notice is { } notice)
        {
            Dot();
            ImGui.TextColored(notice.IsBad ? Palette.Bad : Palette.Accent, notice.Text);
        }
    }

    private void DrawLine()
    {
        if (sharing.Stage is not { } shared)
        {
            Kit.Muted("Local only");
            Kit.Tip("This stage is not a venue of one of your troupes, so only you see it. Register it in Settings, on the Lantern tab, to share it.");
            return;
        }

        if (sharing.IsLive)
        {
            Kit.Icon(FontAwesomeIcon.Circle, Palette.Good);
            ImGui.SameLine();
            ImGui.TextColored(Palette.Good, "Live");
            Kit.Tip(SharingPhrases.LiveLine(true, shared.MayPublish, sharing.Audience));
            if (shared.MayPublish)
            {
                Dot();
                ImGui.TextUnformatted(SharingPhrases.Audience(sharing.Audience));
            }
        }
        else
        {
            Kit.Icon(FontAwesomeIcon.Circle, Palette.Caution);
            ImGui.SameLine();
            ImGui.TextColored(Palette.Caution, "Offline");
            Kit.Tip(SharingPhrases.LiveLine(false, shared.MayPublish, null));
        }

        Dot();
        var standing = sharing.Standing;
        var inStep = standing == Core.Lantern.Standing.InStep;
        ImGui.TextColored(
            sharing.IsBusy ? Palette.Muted : inStep ? Palette.Text : Palette.Caution,
            sharing.IsBusy ? "Asking Lantern…" : SharingPhrases.InBrief(standing, sharing.IsEditingLive, sharing.LatestOnLantern));
        Kit.Tip(SharingPhrases.Standing(shared, standing, sharing.IsBusy, sharing.IsEditingLive, sharing.LatestOnLantern));
    }

    private static void DrawBudgets(Scene scene)
    {
        Meter.Draw(FontAwesomeIcon.Couch, new BudgetGauge(scene.Furnishings.Count, SceneBudget.Furnishings), "furnishings");
        ImGui.SameLine();
        Meter.Draw(FontAwesomeIcon.Lightbulb, new BudgetGauge(scene.Lights.Count, SceneBudget.Lights), "lights");
        ImGui.SameLine();
        Meter.Draw(FontAwesomeIcon.Magic, new BudgetGauge(scene.Effects.Count, SceneBudget.Effects), "effects");
    }

    private static void Dot()
    {
        ImGui.SameLine();
        Kit.Muted("·");
        ImGui.SameLine();
    }
}
