using System.Numerics;

namespace Phantasmagoria.Core.Environment;

public sealed record GradePreset(string Name, string Description, GradeLook Grade);

// Tuned on paper against the game's own range (its files go to saturation -0.6, contrast 0.375, sepia 0.4);
// every one is inside the grade limits.
public static class GradePresets
{
    public static IReadOnlyList<GradePreset> All { get; } =
    [
        new("Noir", "Black and white, hard shadows.", new GradeLook(
            Hue: 0f, Saturation: -1f, Brightness: -0.05f, Contrast: 0.35f,
            TintColor: Vector3.One, TintStrength: 0f, Sepia: 0f, Monochrome: 1f, Crush: 0.06f)),
        new("Blood moon", "Everything washed in deep red.", new GradeLook(
            Hue: 0f, Saturation: -0.2f, Brightness: -0.1f, Contrast: 0.15f,
            TintColor: new Vector3(1f, 0.25f, 0.2f), TintStrength: 0.45f, Sepia: 0f, Monochrome: 0f)),
        new("Sepia", "An old photograph.", new GradeLook(
            Hue: 0f, Saturation: -0.3f, Brightness: 0f, Contrast: 0.05f,
            TintColor: Vector3.One, TintStrength: 0f, Sepia: 0.85f, Monochrome: 0f, Gain: 0.03f)),
        new("Neon night", "Vivid colour with a violet cast.", new GradeLook(
            Hue: 0f, Saturation: 0.6f, Brightness: -0.08f, Contrast: 0.25f,
            TintColor: new Vector3(0.55f, 0.3f, 1f), TintStrength: 0.25f, Sepia: 0f, Monochrome: 0f)),
        new("Cold morning", "Pale and blue.", new GradeLook(
            Hue: 0f, Saturation: -0.15f, Brightness: 0.03f, Contrast: 0f,
            TintColor: new Vector3(0.6f, 0.8f, 1f), TintStrength: 0.25f, Sepia: 0f, Monochrome: 0f)),
        new("Golden hour", "Warm and glowing.", new GradeLook(
            Hue: 0f, Saturation: 0.15f, Brightness: 0f, Contrast: 0.05f,
            TintColor: new Vector3(1f, 0.75f, 0.45f), TintStrength: 0.3f, Sepia: 0f, Monochrome: 0f)),
        new("Faded film", "Soft, washed out colour.", new GradeLook(
            Hue: 0f, Saturation: -0.35f, Brightness: 0.05f, Contrast: -0.2f,
            TintColor: Vector3.One, TintStrength: 0f, Sepia: 0.15f, Monochrome: 0f)),
        new("Dreamlike", "Bright, soft and a little pink.", new GradeLook(
            Hue: 0f, Saturation: 0.25f, Brightness: 0.08f, Contrast: -0.15f,
            TintColor: new Vector3(1f, 0.8f, 1f), TintStrength: 0.15f, Sepia: 0f, Monochrome: 0f)),
    ];
}
