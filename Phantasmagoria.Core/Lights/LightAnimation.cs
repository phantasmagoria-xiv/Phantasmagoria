namespace Phantasmagoria.Core.Lights;

public enum LightAnimationKind
{
    Steady,
    Flicker,
    Pulse,
    ColourCycle,
}

public readonly record struct LightAnimation(LightAnimationKind Kind, float CyclesPerSecond, float Depth)
{
    public static readonly LightAnimation Steady = new(LightAnimationKind.Steady, 0f, 0f);
}
