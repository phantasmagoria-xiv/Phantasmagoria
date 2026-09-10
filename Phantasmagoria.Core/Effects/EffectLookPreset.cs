using System.Numerics;

namespace Phantasmagoria.Core.Effects;

// A ready-made tint, fade and pace for an effect. A preset leaves the effect's size as it is.
public sealed record EffectLookPreset(string Name, Vector3 Tint, float Opacity, float Speed, string Tip)
{
    public static readonly EffectLookPreset GamesOwn = new("Game's own", Vector3.One, 1f, 1f, "The effect's own colours, at its own pace.");

    public static readonly IReadOnlyList<EffectLookPreset> All =
    [
        new("Ember", new Vector3(1.6f, 0.7f, 0.25f), 1f, 0.8f, "Warm orange, a little slower, like coals."),
        new("Frost", new Vector3(0.55f, 0.9f, 1.6f), 0.9f, 0.7f, "Icy blue and unhurried."),
        new("Ghostly", new Vector3(0.85f, 1f, 1.1f), 0.4f, 0.6f, "Pale, faint and slow."),
        new("Gold", new Vector3(1.7f, 1.3f, 0.45f), 1f, 1f, "Bright gold."),
        new("Neon pink", new Vector3(2f, 0.4f, 1.4f), 1f, 1.2f, "Hot pink, a little quicker."),
        new("Toxic", new Vector3(0.6f, 1.8f, 0.3f), 1f, 1f, "Poisonous green."),
        new("Moonlight", new Vector3(0.75f, 0.85f, 1.3f), 0.75f, 0.8f, "Cool silver-blue, softly faded."),
        new("Shadow", new Vector3(0.15f, 0.12f, 0.2f), 0.85f, 0.9f, "Darkened almost to black. Works best on bright effects."),
    ];

    // The look with this preset's tint, opacity and speed, keeping its size.
    public EffectLook On(EffectLook look) => (look with { Tint = Tint, Opacity = Opacity, Speed = Speed }).Clamped();

    public bool Matches(EffectLook look) => look.Tint == Tint && look.Opacity == Opacity && look.Speed == Speed;

    public static EffectLookPreset? Matching(EffectLook look) => All.FirstOrDefault(preset => preset.Matches(look));
}

// A tint as a colour no brighter than white and how bright it is drawn, from none to twice the effect's own.
public static class EffectTint
{
    public static (Vector3 Colour, float Brightness) Split(Vector3 tint)
    {
        var brightness = MathF.Max(tint.X, MathF.Max(tint.Y, tint.Z));
        return brightness <= 0f ? (Vector3.One, 0f) : (tint / brightness, brightness);
    }

    public static Vector3 Joined(Vector3 colour, float brightness) =>
        Vector3.Clamp(colour, Vector3.Zero, Vector3.One) * Math.Clamp(brightness, 0f, EffectLook.BrightestTint);
}
