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

// The studio's bottom row: whether the work is saved and published, how full the stage is, and what the flash limiter is doing.
internal sealed class StatusBar(Workbench bench, TableauSharing sharing, LiveStateController liveState, ClubKit club)
{
    private static readonly (string Noun, FontAwesomeIcon Icon)[] Budgets =
    [
        ("Furnishings", FontAwesomeIcon.Couch),
        ("Lights", FontAwesomeIcon.Lightbulb),
        ("Effects", FontAwesomeIcon.Magic),
        ("Zones", FontAwesomeIcon.Bullseye),
    ];

    public static float Height => ImGui.GetFrameHeight() + ImGui.GetStyle().CellPadding.Y * 2f;

    public void Draw()
    {
        var showsTheStage = bench.Stage is not null && !bench.IsClosed;
        var gauges = showsTheStage ? GaugesOf(bench.Scene) : [];
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var limiter = LimiterText();
        var limiterWidth = Kit.IconWidth(FontAwesomeIcon.ShieldAlt) + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(limiter).X;
        var worded = gauges.Sum(gauge => ImGui.CalcTextSize(Worded(gauge.Noun, gauge.Gauge)).X + spacing * 2f);
        var inWords = worded + limiterWidth <= ImGui.GetContentRegionAvail().X * 0.6f;
        var budgets = inWords ? worded : gauges.Length * (Meter.Width + spacing);

        using var table = ImRaii.Table("status", 2, ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("standing", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("budgets", ImGuiTableColumnFlags.WidthFixed, budgets + limiterWidth);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        DrawStanding();
        ImGui.TableNextColumn();
        DrawBudgets(gauges, inWords, spacing);
        DrawLimiter(limiter);
    }

    private static (string Noun, FontAwesomeIcon Icon, BudgetGauge Gauge)[] GaugesOf(Scene scene) =>
    [
        (Budgets[0].Noun, Budgets[0].Icon, new BudgetGauge(scene.Furnishings.Count, SceneBudget.Furnishings)),
        (Budgets[1].Noun, Budgets[1].Icon, new BudgetGauge(scene.Lights.Count, SceneBudget.Lights)),
        (Budgets[2].Noun, Budgets[2].Icon, new BudgetGauge(scene.Effects.Count, SceneBudget.Effects)),
        (Budgets[3].Noun, Budgets[3].Icon, new BudgetGauge(scene.Zones.Count, SceneBudget.Zones)),
    ];

    private static string Worded(string noun, BudgetGauge gauge) => $"{noun} {gauge.Used}/{gauge.Limit}";

    private void DrawStanding()
    {
        ImGui.AlignTextToFramePadding();
        if (bench.Stage is null)
        {
            Kit.Muted("Not in a house");
            return;
        }

        if (liveState.SuspendReasons != SuspendReasons.None)
        {
            ImGui.TextColored(Palette.Caution, $"Paused: {PlainWords.Of(liveState.SuspendReasons)}");
            Kit.Tip("Phantasmagoria shows nothing while this lasts. Your scene is kept.");
            Dot();
        }

        if (bench.IsClosed)
        {
            Kit.Muted("Only hosts can edit here");
            return;
        }

        ImGui.TextColored(bench.HasUnsavedChanges ? Palette.Muted : Palette.Good, bench.HasUnsavedChanges ? "Saving…" : "Saved");
        Kit.Tip("Your work on this scene is saved on this computer as you go.");
        Dot();
        DrawPublished();
        DrawOffThePlot();

        if (bench.Notice is { } notice)
        {
            Dot();
            var fitted = Kit.Fitted(notice.Text, ImGui.GetContentRegionAvail().X);
            ImGui.TextColored(notice.IsBad ? Palette.Bad : Palette.Accent, fitted);
            Kit.Tip(fitted == notice.Text ? null : notice.Text);
        }
    }

    private void DrawPublished()
    {
        if (sharing.Stage is not { } shared)
        {
            Kit.Muted("Local only");
            Kit.Tip("This house isn't a venue of one of your groups, so only you see it. To share it, register it in Settings, on the Lantern tab.");
            return;
        }

        var standing = sharing.Standing;
        var inStep = standing == Core.Lantern.Standing.InStep;
        ImGui.TextColored(
            sharing.IsBusy ? Palette.Muted : inStep ? Palette.Text : Palette.Caution,
            sharing.IsBusy ? "Asking Lantern…" : SharingPhrases.InBrief(standing, sharing.IsEditingLive, sharing.LatestOnLantern));
        Kit.Tip(SharingPhrases.Standing(shared, standing, sharing.IsBusy, sharing.IsEditingLive, sharing.LatestOnLantern));
    }

    // What a yard holds off its plot is hidden from everyone, so it is pointed out wherever the host is looking.
    private void DrawOffThePlot()
    {
        if (bench.Land is not { } land || land.OffTheLand(bench.Scene).ToList() is not { Count: > 0 } off)
        {
            return;
        }

        Dot();
        ImGui.TextColored(Palette.Caution, $"{off.Count} off the plot");
        Kit.Tip("Nobody sees what stands off the plot, and publishing leaves it out. Click to select it, to move it back on.");
        if (ImGui.IsItemClicked())
        {
            bench.Selection.Select(off);
        }
    }

    private static void DrawBudgets((string Noun, FontAwesomeIcon Icon, BudgetGauge Gauge)[] gauges, bool inWords, float spacing)
    {
        foreach (var (noun, icon, gauge) in gauges)
        {
            if (inWords)
            {
                var colour = gauge.Level switch
                {
                    BudgetLevel.Full => Palette.Bad,
                    BudgetLevel.NearlyFull => Palette.Caution,
                    _ => Palette.Muted,
                };
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(colour, Worded(noun, gauge));
                Kit.Tip(TipOf(noun, gauge));
                ImGui.SameLine(0f, spacing * 2f);
            }
            else
            {
                Meter.Draw(icon, gauge, noun.ToLowerInvariant());
                ImGui.SameLine();
            }
        }
    }

    private static string TipOf(string noun, BudgetGauge gauge) =>
        noun == Budgets[0].Noun ? $"{gauge.Describe("furnishings")} Text, pictures, models and scenery count as furnishings." : gauge.Describe(noun.ToLowerInvariant());

    private string LimiterText() => club.Limiter is { IsSmoothing: false, LightsHeldBack: 0 } ? "Flash limiter: idle" : "Flash limiter: active";

    private void DrawLimiter(string text)
    {
        var passing = club.Limiter is { IsSmoothing: false, LightsHeldBack: 0 };
        var colour = passing ? Palette.Good : Palette.Caution;
        ImGui.AlignTextToFramePadding();
        Kit.Icon(FontAwesomeIcon.ShieldAlt, colour);
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.TextColored(colour, text);
        Kit.Tip($"Phantasmagoria never shows more than {FlashLimiter.MostFlashesPerSecond} flashes a second, whatever a scene asks for. You can't turn this limit off. Right now: {club.LimiterSays}.");
    }

    private static void Dot()
    {
        ImGui.SameLine();
        Kit.Muted("·");
        ImGui.SameLine();
    }
}
