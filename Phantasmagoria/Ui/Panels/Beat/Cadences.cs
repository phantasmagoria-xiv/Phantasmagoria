using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Beat;

// How often something comes round, as an animator and a motion both ask it: at a rate of its own, or counted on the stage's beat.
internal static class Cadences
{
    private static readonly string[] Ways = ["At its own rate", "On the beat"];
    private static readonly string[] Units = ["beats", "bars"];

    // Gives the name of what was changed, for the undo step, or nothing when nothing was.
    public static string? Draw(ref float cyclesPerSecond, ref BeatSpan every, float fastest, string once, bool stageKeepsABeat)
    {
        string? changed = null;
        var way = every.IsCounted ? 1 : 0;
        PropertyGrid.Row("Runs", "On the beat, it keeps time with the stage's tempo for everyone. Without a tempo it falls back to its own rate.");
        if (ImGui.Combo("##way", ref way, Ways, Ways.Length))
        {
            every = way == 1 ? BeatSpan.EveryBeat : default;
            changed = "way";
        }

        if (!every.IsCounted)
        {
            PropertyGrid.Row("Rate", $"How many times a second {once}.");
            if (ImGui.SliderFloat("##rate", ref cyclesPerSecond, 0f, fastest, "%.2f /s"))
            {
                changed = "rate";
            }

            return changed;
        }

        var (count, unit) = (every.Count, every.Unit == BeatUnit.Bars ? 1 : 0);
        PropertyGrid.Row("Every", $"Beats or bars while {once}. 0.5 is a half.");
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.SetNextItemWidth(width * 0.45f);
        if (ImGui.DragFloat("##count", ref count, 0.125f, BeatSpan.Shortest, BeatSpan.Longest, "%.3g"))
        {
            changed = "count";
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(-float.Epsilon);
        if (ImGui.Combo("##unit", ref unit, Units, Units.Length))
        {
            changed = "unit";
        }

        every = BeatSpan.Sound(unit == 1 ? BeatUnit.Bars : BeatUnit.Beats, count) is { IsCounted: true } sound ? sound : BeatSpan.EveryBeat;
        if (!stageKeepsABeat)
        {
            PropertyGrid.Row(string.Empty);
            Kit.MutedWrapped("The stage keeps no beat yet, so this runs at its own rate until one is set.");
        }

        return changed;
    }
}
