using Phantasmagoria.Core.Beat;

namespace Phantasmagoria.Core.Studio;

// How a timeline's milliseconds lie across its pixels: the zoom, and the moment at its left edge.
public readonly record struct TimeScale(float PixelsPerSecond, float StartMs)
{
    public const float FarthestOut = 0.25f;
    public const float ClosestIn = 2000f;
    private const float RoomPastTheEnd = 0.08f;
    private const int ShortestCueShownMs = 1000;

    public float XOf(double ms) => (float)((ms - StartMs) * PixelsPerSecond / 1000d);

    public float MsAt(float x) => StartMs + x * 1000f / PixelsPerSecond;

    public float MsAcross(float width) => width * 1000f / PixelsPerSecond;

    // The whole cue in view, with a little room after its end to drop a keyframe on.
    public static TimeScale Fitting(int durationMs, float width) =>
        new(Math.Clamp(Math.Max(width, 1f) * 1000f / LengthShown(durationMs), FarthestOut, ClosestIn), 0f);

    // The moment under the pointer stays under it.
    public TimeScale ZoomedAbout(float x, float factor)
    {
        if (!float.IsFinite(factor) || factor <= 0f)
        {
            return this;
        }

        var under = MsAt(x);
        var zoomed = Math.Clamp(PixelsPerSecond * factor, FarthestOut, ClosestIn);
        return new TimeScale(zoomed, under - x * 1000f / zoomed);
    }

    public TimeScale ScrolledBy(float pixels) => this with { StartMs = StartMs + pixels * 1000f / PixelsPerSecond };

    // Never zoomed out past the whole cue, and never scrolled to before its start or beyond its end.
    public TimeScale Within(int durationMs, float width)
    {
        var fitting = Fitting(durationMs, width).PixelsPerSecond;
        var zoom = float.IsFinite(PixelsPerSecond) ? Math.Clamp(PixelsPerSecond, fitting, Math.Max(fitting, ClosestIn)) : fitting;
        var latestStart = Math.Max(0f, LengthShown(durationMs) - Math.Max(width, 1f) * 1000f / zoom);
        return new TimeScale(zoom, float.IsFinite(StartMs) ? Math.Clamp(StartMs, 0f, latestStart) : 0f);
    }

    private static float LengthShown(int durationMs) => Math.Max(durationMs, ShortestCueShownMs) * (1f + RoomPastTheEnd);
}

// The lines a timeline is ruled with and snapped to: one every step, and every so many of them drawn stronger.
public readonly record struct TimeGrid(double StepMs, int StrongEvery)
{
    private static readonly (double Seconds, int StrongEvery)[] RoundSteps =
    [
        (0.01, 10), (0.02, 5), (0.05, 2), (0.1, 10), (0.2, 5), (0.5, 2), (1, 5), (2, 5), (5, 2), (10, 6), (15, 4), (30, 2),
        (60, 5), (120, 5), (300, 2), (600, 6), (1800, 2), (3600, 1),
    ];

    private const double FinestPartOfABeat = 0.25;

    // The finest round number of seconds whose lines stand at least so far apart.
    public static TimeGrid InSeconds(float pixelsPerSecond, float closestPixels)
    {
        foreach (var (seconds, strongEvery) in RoundSteps)
        {
            if (seconds * pixelsPerSecond >= closestPixels)
            {
                return new TimeGrid(seconds * 1000d, strongEvery);
            }
        }

        return new TimeGrid(RoundSteps[^1].Seconds * 1000d, RoundSteps[^1].StrongEvery);
    }

    // Beats counted from the start of the cue, with the bars drawn stronger. Halves and quarters of a beat when
    // there is room for them, and whole bars, then twos and fours of them, when beats would crowd.
    public static TimeGrid OnTheBeat(Tempo tempo, float pixelsPerSecond, float closestPixels)
    {
        var beatMs = tempo.SecondsPerBeat * 1000d;
        var beatPixels = tempo.SecondsPerBeat * pixelsPerSecond;
        if (beatPixels >= closestPixels)
        {
            var part = 1d;
            while (part > FinestPartOfABeat && beatPixels * part / 2d >= closestPixels)
            {
                part /= 2d;
            }

            return new TimeGrid(beatMs * part, (int)Math.Round(tempo.BeatsPerBar / part));
        }

        var bars = 1;
        while (beatPixels * tempo.BeatsPerBar * bars < closestPixels && bars < 1 << 16)
        {
            bars *= 2;
        }

        return new TimeGrid(beatMs * tempo.BeatsPerBar * bars, 4);
    }

    public int Snapped(double ms, int durationMs) =>
        (int)Math.Clamp(Math.Round(Math.Round(ms / StepMs) * StepMs), 0d, Math.Max(durationMs, 0));

    public bool IsStrong(long line) => StrongEvery <= 1 || line % StrongEvery == 0;

    public double At(long line) => line * StepMs;

    // The lines between two moments, counted from the start of the cue.
    public (long First, long Last) LinesBetween(double fromMs, double toMs) =>
        ((long)Math.Ceiling(Math.Max(fromMs, 0d) / StepMs), (long)Math.Floor(toMs / StepMs));
}

public static class KeyframeHits
{
    // The keyframe nearest the pointer, when one is within reach. Of two as near, the later, which is drawn on top.
    public static int Nearest(IReadOnlyList<int> keyframesAtMs, TimeScale scale, float x, float reach)
    {
        var (nearest, nearestDistance) = (-1, reach);
        for (var index = 0; index < keyframesAtMs.Count; index++)
        {
            var distance = MathF.Abs(scale.XOf(keyframesAtMs[index]) - x);
            if (distance <= nearestDistance)
            {
                (nearest, nearestDistance) = (index, distance);
            }
        }

        return nearest;
    }

    // Where a dragged keyframe comes to rest: snapped unless held free, inside the cue, and never on top of another
    // keyframe of its track, which it would replace.
    public static int? Landing(double draggedToMs, int durationMs, TimeGrid? snapTo, IReadOnlyList<int> othersAtMs)
    {
        var wanted = snapTo is { } grid
            ? grid.Snapped(draggedToMs, durationMs)
            : (int)Math.Clamp(Math.Round(draggedToMs), 0d, Math.Max(durationMs, 0));
        return othersAtMs.Contains(wanted) ? null : wanted;
    }
}
