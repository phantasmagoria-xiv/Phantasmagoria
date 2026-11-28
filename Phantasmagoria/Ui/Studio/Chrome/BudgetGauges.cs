using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Chrome;

internal readonly record struct ShownGauge(string Noun, FontAwesomeIcon Icon, BudgetGauge Gauge);

internal readonly record struct ShownKind(string Noun, int Count, FontAwesomeIcon Icon);

// How full the stage is: a count against its limit for each budget, in words where there is room and as meters where
// there is not, and what kinds the furnishings are.
internal sealed class BudgetGauges(Workbench bench)
{
    private static readonly (string Noun, FontAwesomeIcon Icon)[] Budgets =
    [
        ("Furnishings", FontAwesomeIcon.Couch),
        ("Lights", FontAwesomeIcon.Lightbulb),
        ("Effects", FontAwesomeIcon.Magic),
        ("Zones", FontAwesomeIcon.Bullseye),
    ];

    // In the order FurnishingMix gives the kinds.
    private static readonly FontAwesomeIcon[] MixIcons = [FontAwesomeIcon.Couch, FontAwesomeIcon.Mountain, FontAwesomeIcon.Font, FontAwesomeIcon.Image, FontAwesomeIcon.Cube];

    private bool ShowsTheStage => bench.Stage is not null && !bench.IsClosed;

    public ShownGauge[] Gauges()
    {
        if (!ShowsTheStage)
        {
            return [];
        }

        // An open-world stage holds as much as its anchor's size allows.
        var (scene, budget) = (bench.Scene, bench.StageBudget);
        return
        [
            new(Budgets[0].Noun, Budgets[0].Icon, new BudgetGauge(scene.Furnishings.Count, budget.Furnishings)),
            new(Budgets[1].Noun, Budgets[1].Icon, new BudgetGauge(scene.Lights.Count, budget.Lights)),
            new(Budgets[2].Noun, Budgets[2].Icon, new BudgetGauge(scene.Effects.Count, budget.Effects)),
            new(Budgets[3].Noun, Budgets[3].Icon, new BudgetGauge(scene.Zones.Count, budget.Zones)),
        ];
    }

    public ShownKind[] Mix() => ShowsTheStage
        ? [.. FurnishingMix.Of(bench.Scene).Select((kind, at) => new ShownKind(kind.Noun, kind.Count, MixIcons[at])).Where(kind => kind.Count > 0)]
        : [];

    public static float WidthInWords(ShownGauge[] gauges, ShownKind[] mix)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var mixWidth = mix.Sum(kind => Kit.IconWidth(kind.Icon) + ImGui.GetStyle().ItemInnerSpacing.X + ImGui.CalcTextSize(kind.Count.ToString()).X + spacing);
        return mixWidth + gauges.Sum(gauge => ImGui.CalcTextSize(Worded(gauge.Noun, gauge.Gauge)).X + spacing * 2f);
    }

    public static float WidthAsMeters(ShownGauge[] gauges) => gauges.Length * (Meter.Width + ImGui.GetStyle().ItemSpacing.X);

    // Small is for a line that must stay quiet: a count and a short bar, and the limit written out once it is near.
    public void Draw(ShownGauge[] gauges, ShownKind[] mix, bool inWords, bool small = false)
    {
        var spacing = ImGui.GetStyle().ItemSpacing.X;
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
                Meter.Draw(icon, gauge, noun.ToLowerInvariant(), small, small ? TipOf(noun, gauge) : null);
                ImGui.SameLine();
            }
        }
    }

    private static string Worded(string noun, BudgetGauge gauge) => $"{noun} {gauge.Used}/{gauge.Limit}";

    // Each kind sharing the furnishing budget, as an icon and its count.
    private static void DrawMix(ShownKind[] mix, float spacing)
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
}
