using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Beat;

public readonly record struct BeatPhase(long Bar, int BeatInBar, float WithinBeat);

// The beat a stage keeps. The anchor is a downbeat by Lantern's clock, so every client counts the same beats.
public sealed record Tempo(float BeatsPerMinute, long AnchorMs, int BeatsPerBar = Tempo.UsualBeatsPerBar)
{
    public const float Slowest = 20f;
    public const float Fastest = 300f;
    public const int UsualBeatsPerBar = 4;
    public const int MostBeatsPerBar = 16;

    [JsonIgnore]
    public double SecondsPerBeat => 60d / BeatsPerMinute;

    public static Tempo? Sound(float beatsPerMinute, long anchorMs, int beatsPerBar = UsualBeatsPerBar) =>
        float.IsFinite(beatsPerMinute) && beatsPerMinute > 0f
            ? new Tempo(
                Math.Clamp(beatsPerMinute, Slowest, Fastest),
                anchorMs,
                beatsPerBar is >= 1 and <= MostBeatsPerBar ? beatsPerBar : UsualBeatsPerBar)
            : null;

    public double BeatsAt(double seconds) => (seconds - AnchorMs / 1000d) * BeatsPerMinute / 60d;

    public BeatPhase PhaseAt(double seconds)
    {
        var beats = BeatsAt(seconds);
        var whole = Math.Floor(beats);
        var bar = Math.Floor(whole / BeatsPerBar);
        return new BeatPhase((long)bar, (int)(whole - bar * BeatsPerBar), (float)(beats - whole));
    }

    // The same beat, with the bar starting on the beat now sounding.
    public Tempo WithDownbeatAt(double seconds) =>
        this with { AnchorMs = AnchorMs + (long)Math.Round(Math.Floor(BeatsAt(seconds)) * SecondsPerBeat * 1000d) };
}

public enum BeatUnit
{
    None,
    Beats,
    Bars,
}

// A length counted on the stage's beat: every two beats, every bar, every quarter beat.
public readonly record struct BeatSpan(BeatUnit Unit, float Count)
{
    public const float Shortest = 0.125f;
    public const float Longest = 64f;

    public static readonly BeatSpan EveryBeat = new(BeatUnit.Beats, 1f);
    public static readonly BeatSpan EveryBar = new(BeatUnit.Bars, 1f);

    [JsonIgnore]
    public bool IsCounted => Unit is BeatUnit.Beats or BeatUnit.Bars && float.IsFinite(Count) && Count > 0f;

    public static BeatSpan Sound(BeatUnit unit, float count) =>
        new BeatSpan(unit, count) is { IsCounted: true } ? new(unit, Math.Clamp(count, Shortest, Longest)) : default;

    public double InBeats(Tempo tempo) => Math.Clamp(Count, Shortest, Longest) * (Unit == BeatUnit.Bars ? tempo.BeatsPerBar : 1);
}

// How far through its cycles something is: counted on the beat when the stage keeps one, and at its own rate otherwise.
public static class Cadence
{
    public static bool IsOnTheBeat(BeatSpan every, Tempo? tempo) => tempo is not null && every.IsCounted;

    public static double CyclesPerSecond(float ownRate, BeatSpan every, Tempo? tempo) =>
        tempo is not null && every.IsCounted
            ? tempo.BeatsPerMinute / 60d / every.InBeats(tempo)
            : float.IsFinite(ownRate) ? Math.Max(ownRate, 0f) : 0d;

    // A cycle that would run faster than allowed is lengthened: doubled until it fits when counted on the beat, so it stays in time.
    public static double CyclesAt(double seconds, float ownRate, BeatSpan every, Tempo? tempo, double fastestPerSecond)
    {
        if (tempo is null || !every.IsCounted)
        {
            return seconds * Math.Min(CyclesPerSecond(ownRate, every, tempo), fastestPerSecond);
        }

        var beatsPerCycle = every.InBeats(tempo);
        var rate = tempo.BeatsPerMinute / 60d / beatsPerCycle;
        while (rate > fastestPerSecond)
        {
            rate /= 2d;
            beatsPerCycle *= 2d;
        }

        return tempo.BeatsAt(seconds) / beatsPerCycle;
    }
}
