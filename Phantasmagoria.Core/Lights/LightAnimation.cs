using System.Text.Json.Serialization;
using Phantasmagoria.Core.Beat;

namespace Phantasmagoria.Core.Lights;

public enum LightAnimationKind
{
    Steady,
    Flicker,
    Pulse,
    ColourCycle,
    Chase,
    Pattern,
    Strobe,
}

public enum LightPattern
{
    Alternate,
    Checker,
    Wave,
    Random,
}

// One cycle lasts Every when the stage keeps a tempo and Every is counted, and otherwise runs at CyclesPerSecond.
// For a chase or a pattern, which run over the lights sharing a group, one cycle is one step.
public readonly record struct LightAnimation(LightAnimationKind Kind, float CyclesPerSecond, float Depth)
{
    public const float WidestChase = 24f;
    public const float ShortestDuty = 0.05f;
    public const float LongestDuty = 0.95f;
    public const float SoftenedStrobeLevel = 0.5f;

    public static readonly LightAnimation Steady = new(LightAnimationKind.Steady, 0f, 0f);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public BeatSpan Every { get; init; }

    // How far through its cycle the light starts.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Phase { get; init; }

    // Chase and pattern: lights snap on and off instead of fading.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HardEdged { get; init; }

    // Chase: how many lights are lit at once. None given means one.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Width { get; init; }

    // Chase: runs to the end and back instead of round again.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Bounces { get; init; }

    // Chase and pattern: the group is taken as a ring, in order around its centre, instead of as a line.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Around { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public LightPattern Pattern { get; init; }

    // Random pattern: every client draws the same lots from it.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public uint Seed { get; init; }

    // Strobe: the part of each cycle the light is on. None given means half.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public float Duty { get; init; }

    // Only shown as written to a viewer who grants flashing.
    [JsonIgnore]
    public bool Flashes => Kind == LightAnimationKind.Strobe || (Kind is LightAnimationKind.Chase or LightAnimationKind.Pattern && HardEdged);

    [JsonIgnore]
    public bool RunsOverAGroup => Kind is LightAnimationKind.Chase or LightAnimationKind.Pattern;

    // An animation read from outside, brought within what may be played.
    public static LightAnimation Sound(LightAnimation read, float fastestCyclesPerSecond)
    {
        if (!Enum.IsDefined(read.Kind) || read.Kind == LightAnimationKind.Steady)
        {
            return Steady;
        }

        var kind = read.Kind;
        return new LightAnimation(kind, Within(read.CyclesPerSecond, fastestCyclesPerSecond), Within(read.Depth, 1f))
        {
            Every = BeatSpan.Sound(read.Every.Unit, read.Every.Count),
            Phase = float.IsFinite(read.Phase) ? read.Phase - MathF.Floor(read.Phase) : 0f,
            HardEdged = read.HardEdged && read.RunsOverAGroup,
            Width = kind == LightAnimationKind.Chase ? Within(read.Width, WidestChase) : 0f,
            Bounces = read.Bounces && kind == LightAnimationKind.Chase,
            Around = read.Around && read.RunsOverAGroup,
            Pattern = kind == LightAnimationKind.Pattern && Enum.IsDefined(read.Pattern) ? read.Pattern : default,
            Seed = kind == LightAnimationKind.Pattern ? read.Seed : 0,
            Duty = kind == LightAnimationKind.Strobe && float.IsFinite(read.Duty) && read.Duty > 0f ? Math.Clamp(read.Duty, ShortestDuty, LongestDuty) : 0f,
        };
    }

    private static float Within(float value, float most) => float.IsFinite(value) ? Math.Clamp(value, 0f, most) : 0f;
}
