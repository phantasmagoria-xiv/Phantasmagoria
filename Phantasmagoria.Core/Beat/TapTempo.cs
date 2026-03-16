namespace Phantasmagoria.Core.Beat;

// Turns taps into a tempo. A missed tap counts as the beats it skipped and a tap far off the beat is left out,
// and the first tap is taken as the downbeat.
public sealed class TapTempo
{
    public const int FewestTaps = 3;
    private const int TapsKept = 12;
    private const long LongestGapMs = 3200;
    private const long ShortestGapMs = 150;
    private const double FarOffTheBeat = 0.25;

    private readonly List<long> taps = [];

    public int Taps => taps.Count;

    public void Tap(long timeMs)
    {
        if (taps.Count > 0 && timeMs - taps[^1] is > LongestGapMs or < 0)
        {
            taps.Clear();
        }

        if (taps.Count > 0 && timeMs - taps[^1] < ShortestGapMs)
        {
            return;
        }

        taps.Add(timeMs);
        if (taps.Count > TapsKept)
        {
            taps.RemoveAt(0);
        }
    }

    public void Reset() => taps.Clear();

    public Tempo? Estimate(int beatsPerBar = Tempo.UsualBeatsPerBar) => From(taps, beatsPerBar);

    public static Tempo? From(IReadOnlyList<long> taps, int beatsPerBar = Tempo.UsualBeatsPerBar)
    {
        if (taps.Count < FewestTaps)
        {
            return null;
        }

        var gaps = Enumerable.Range(1, taps.Count - 1).Select(index => (double)(taps[index] - taps[index - 1])).Order().ToArray();
        var usualGap = gaps[(gaps.Length - 1) / 2];
        if (usualGap <= 0d)
        {
            return null;
        }

        var beats = new double[taps.Count];
        for (var index = 1; index < taps.Count; index++)
        {
            beats[index] = beats[index - 1] + Math.Max(1d, Math.Round((taps[index] - taps[index - 1]) / usualGap));
        }

        var all = Enumerable.Range(0, taps.Count).ToArray();
        var (start, beatMs) = LineThrough(taps, beats, all);
        var onTheBeat = all.Where(index => Math.Abs(taps[index] - (start + beats[index] * beatMs)) <= FarOffTheBeat * beatMs).ToArray();
        if (onTheBeat.Length >= FewestTaps && onTheBeat.Length < all.Length)
        {
            (start, beatMs) = LineThrough(taps, beats, onTheBeat);
        }

        if (!double.IsFinite(beatMs) || beatMs <= 0d)
        {
            return null;
        }

        var beatsPerMinute = (float)(Math.Round(600_000d / beatMs) / 10d);
        if (beatsPerMinute is < Tempo.Slowest or > Tempo.Fastest)
        {
            return null;
        }

        var roundedBeatMs = 60_000d / beatsPerMinute;
        var kept = onTheBeat.Length >= FewestTaps ? onTheBeat : all;
        var anchor = kept.Average(index => taps[index] - beats[index] * roundedBeatMs);
        return Tempo.Sound(beatsPerMinute, (long)Math.Round(anchor), beatsPerBar);
    }

    private static (double Start, double BeatMs) LineThrough(IReadOnlyList<long> taps, double[] beats, int[] chosen)
    {
        var meanBeat = chosen.Average(index => beats[index]);
        var meanTime = chosen.Average(index => (double)taps[index]);
        var spread = chosen.Sum(index => (beats[index] - meanBeat) * (beats[index] - meanBeat));
        var slope = chosen.Sum(index => (beats[index] - meanBeat) * (taps[index] - meanTime)) / spread;
        return (meanTime - slope * meanBeat, slope);
    }
}
