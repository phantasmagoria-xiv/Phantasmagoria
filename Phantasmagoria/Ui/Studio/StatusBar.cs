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

// The studio's bottom row, read left to right: is it saved here, what do guests see, and how full is the stage.
internal sealed class StatusBar(Workbench bench, TableauSharing sharing, LiveStateController liveState)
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
        var mix = showsTheStage ? FurnishingMix.Of(bench.Scene).Select((kind, at) => (kind.Noun, kind.Count, Icon: MixIcons[at])).Where(kind => kind.Count > 0).ToArray() : [];
        var mixWidth = mix.Sum(kind => Kit.IconWidth(kind.Icon) + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(kind.Count.ToString()).X + spacing);
        var worded = mixWidth + gauges.Sum(gauge => ImGui.CalcTextSize(Worded(gauge.Noun, gauge.Gauge)).X + spacing * 2f);
        var inWords = worded <= ImGui.GetContentRegionAvail().X * 0.6f;
        var budgets = inWords ? worded : gauges.Length * (Meter.Width + spacing);

        using var table = ImRaii.Table("status", 2, ImGuiTableFlags.NoSavedSettings);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn("standing", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("budgets", ImGuiTableColumnFlags.WidthFixed, budgets);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        DrawStanding();
        ImGui.TableNextColumn();
        DrawBudgets(gauges, inWords ? mix : [], spacing, inWords);
    }

    // In the order FurnishingMix gives the kinds.
    private static readonly FontAwesomeIcon[] MixIcons = [FontAwesomeIcon.Couch, FontAwesomeIcon.Mountain, FontAwesomeIcon.Font, FontAwesomeIcon.Image, FontAwesomeIcon.Cube];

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

        var saved = !bench.HasUnsavedChanges;
        Labelled(FontAwesomeIcon.Save, saved ? Palette.Good : Palette.Muted, saved ? "Saved on this PC" : "Saving…");
        Kit.Tip("Your work is saved on this computer as you go. This doesn't share it: the next part shows what guests see.");
        Dot();
        DrawPublished();
        DrawOffThePlot();
        DrawSceneryLoading();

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
            Labelled(FontAwesomeIcon.UserLock, Palette.Muted, "Only you see this");
            Kit.Tip("This house isn't a venue of one of your groups, so nobody else sees it. To share it, register it in Settings, on the Lantern tab.");
            return;
        }

        var standing = sharing.Standing;
        var inStep = standing == Core.Lantern.Standing.InStep;
        var words = sharing.IsBusy ? "Checking with Lantern…" : SharingPhrases.WhoSees(standing, sharing.IsEditingLive, shared.MayPublish, sharing.LatestOnLantern);
        Labelled(FontAwesomeIcon.Users, sharing.IsBusy ? Palette.Muted : inStep ? Palette.Text : Palette.Caution, words);
        var publish = SharingPhrases.PublishLabel(shared, standing, bench.Scene.IsEmpty);
        Kit.Tip(SharingPhrases.Standing(shared, standing, sharing.IsBusy, sharing.IsEditingLive, sharing.LatestOnLantern)
            + (publish is null ? string.Empty : $"\n\nTo share your changes, use \"{publish}\" at the top of the studio."));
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
        Kit.Tip("Hidden from everyone and left out of publishing. Click to select them.");
        if (ImGui.IsItemClicked())
        {
            bench.Selection.Select(off);
        }
    }

    private void DrawSceneryLoading()
    {
        if (bench.SceneryLoading is not (> 0 and var loading))
        {
            return;
        }

        Dot();
        Labelled(FontAwesomeIcon.Hourglass, Palette.Muted, $"Loading scenery: {loading}");
        Kit.Tip("These pieces of scenery are still loading from the game's files. They appear on their own when they're ready.");
    }

    private void DrawBudgets((string Noun, FontAwesomeIcon Icon, BudgetGauge Gauge)[] gauges, (string Noun, int Count, FontAwesomeIcon Icon)[] mix, float spacing, bool inWords)
    {
        foreach (var (noun, icon, gauge) in gauges)
        {
            if (inWords)
            {
                var colour = gauge.Level switch
                {
                    BudgetLevel.Full => Palette.Bad,
                    BudgetLevel.NearlyFull => Palette.Caution,
                    _ => Palette.Text,
                };
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(colour, Worded(noun, gauge));
                Kit.Tip(TipOf(noun, gauge));
                if (noun == Budgets[0].Noun)
                {
                    DrawMix(mix, spacing);
                }

                ImGui.SameLine(0f, spacing * 2f);
            }
            else
            {
                Meter.Draw(icon, gauge, noun.ToLowerInvariant());
                ImGui.SameLine();
            }
        }
    }

    // Each kind sharing the furnishing budget, as an icon and its count.
    private static void DrawMix((string Noun, int Count, FontAwesomeIcon Icon)[] mix, float spacing)
    {
        foreach (var (kindNoun, count, icon) in mix)
        {
            ImGui.SameLine(0f, spacing);
            using (ImRaii.Group())
            {
                Kit.Icon(icon, Palette.Muted);
                ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
                Kit.Muted(count.ToString());
            }

            Kit.Tip(Counted.Of(count, kindNoun));
        }
    }

    private string TipOf(string noun, BudgetGauge gauge) =>
        noun == Budgets[0].Noun
            ? $"{gauge.Describe("furnishings")}\nShared by every kind. Here: {(bench.Scene.Furnishings.IsEmpty ? "none yet" : FurnishingMix.InWords(bench.Scene))}."
            : gauge.Describe(noun.ToLowerInvariant());

    private static void Labelled(FontAwesomeIcon icon, System.Numerics.Vector4 colour, string text)
    {
        Kit.Icon(icon, colour);
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.TextColored(colour, text);
    }

    private static void Dot()
    {
        ImGui.SameLine();
        Kit.Muted("·");
        ImGui.SameLine();
    }
}
