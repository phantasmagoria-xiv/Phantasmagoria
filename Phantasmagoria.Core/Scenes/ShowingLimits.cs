using Phantasmagoria.Core.Effects;

namespace Phantasmagoria.Core.Scenes;

// How much of other people's scenes this computer draws. Kept on this computer and never sent.
public sealed record ShowingLimits
{
    public const float NearestDistance = 10f;
    public const float FarthestDistance = 200f;
    public const float DimmestLights = 0.25f;

    public static readonly ShowingLimits Everything = new();

    public int Furnishings { get; init; } = SceneBudget.Furnishings;

    public int Lights { get; init; } = SceneBudget.Lights;

    public int Effects { get; init; } = SceneBudget.Effects;

    // Yalms from the player. Nothing farther is drawn. None means no limit.
    public float? Distance { get; init; }

    public float LightStrength { get; init; } = 1f;

    public bool Movement { get; init; } = true;

    public bool LightAnimation { get; init; } = true;

    // Shadows cast by a scene's lights, the costliest part of them to draw.
    public bool Shadows { get; init; } = true;

    // An effect drawn larger or brighter than these is drawn at them. A large, bright effect can fill the view.
    public float LargestEffects { get; init; } = EffectLook.LargestSize;

    public float BrightestEffects { get; init; } = EffectLook.BrightestTint;

    public bool AlsoForMyOwnScenes { get; init; }

    public bool ChangesNothing => Tidied() with { AlsoForMyOwnScenes = false } == Everything;

    public ShowingLimits Tidied() => this with
    {
        Furnishings = Math.Clamp(Furnishings, 0, SceneBudget.Furnishings),
        Lights = Math.Clamp(Lights, 0, SceneBudget.Lights),
        Effects = Math.Clamp(Effects, 0, SceneBudget.Effects),
        Distance = Distance is { } distance && float.IsFinite(distance) ? Math.Clamp(distance, NearestDistance, FarthestDistance) : null,
        LightStrength = float.IsFinite(LightStrength) ? Math.Clamp(LightStrength, DimmestLights, 1f) : 1f,
        LargestEffects = float.IsFinite(LargestEffects) ? Math.Clamp(LargestEffects, 1f, EffectLook.LargestSize) : EffectLook.LargestSize,
        BrightestEffects = float.IsFinite(BrightestEffects) ? Math.Clamp(BrightestEffects, 1f, EffectLook.BrightestTint) : EffectLook.BrightestTint,
    };
}

public readonly record struct SkippedByLimits(int Furnishings, int Lights, int Effects)
{
    public bool IsNone => Furnishings == 0 && Lights == 0 && Effects == 0;
}
