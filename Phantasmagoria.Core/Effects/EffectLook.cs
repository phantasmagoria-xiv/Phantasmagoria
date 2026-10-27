using System.Numerics;
using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Effects;

// How a placed effect is drawn over what its game file draws: tinted, faded, stretched, and played faster or slower.
// Every guest's game applies these to its own copy of the effect. No file is changed or sent.
public sealed record EffectLook
{
    public const float BrightestTint = 2f;
    public const float SmallestSize = 0.1f;
    public const float LargestSize = 4f;
    public const float SlowestSpeed = 0.25f;
    public const float FastestSpeed = 3f;

    public static readonly EffectLook Plain = new();

    // Multiplies the effect's own colours, so a tint can darken or brighten but cannot add a colour the effect lacks.
    public Vector3 Tint { get; init; } = Vector3.One;

    // Redraws the effect in this colour, each part 0 to 1, in its own light and shade (EffectRecolour). The tint then
    // multiplies over it. Unset, the effect keeps the colours its file gives it.
    public Vector3? Recolour { get; init; }

    public float Opacity { get; init; } = 1f;

    // Along the effect's own sides, after it is turned.
    public Vector3 Size { get; init; } = Vector3.One;

    public float Speed { get; init; } = 1f;

    [JsonIgnore]
    public bool IsPlain => Equals(Plain);

    [JsonIgnore]
    public Vector4 Colour => new(Tint, Opacity);

    public EffectLook Clamped() => new()
    {
        Tint = Vector3.Clamp(Finite(Tint, Vector3.One), Vector3.Zero, new Vector3(BrightestTint)),
        Recolour = Recolour is { } colour ? Vector3.Clamp(Finite(colour, Vector3.One), Vector3.Zero, Vector3.One) : null,
        Opacity = Math.Clamp(float.IsFinite(Opacity) ? Opacity : 1f, 0f, 1f),
        Size = Vector3.Clamp(Finite(Size, Vector3.One), new Vector3(SmallestSize), new Vector3(LargestSize)),
        Speed = Math.Clamp(float.IsFinite(Speed) ? Speed : 1f, SlowestSpeed, FastestSpeed),
    };

    private static Vector3 Finite(Vector3 value, Vector3 fallback) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) ? value : fallback;
}

// When a placed effect plays.
public enum EffectPlayback
{
    // Again and again, in step for every guest.
    Loop,

    // Once, when it appears, and then left to finish or linger.
    Hold,

    // Only when a cue fires it.
    OnCue,
}
