using System.Numerics;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Lights;

// One light as it should look and stand at one moment.
public readonly record struct LightFrame(Guid Id, LightLook Look, Vector3 Position, Quaternion Aim);

// A scene's lights with their places in their groups worked out once, ready to be asked how each looks at any moment.
// The answer depends only on the lights, the tempo and the time, so every client with the same clock shows the same.
public sealed class LightChoreography
{
    public const float FastestColourCycle = 6f;

    public static readonly LightChoreography Empty = new([], []);

    private readonly record struct Part(SceneLight Light, int Seed, GroupPlace Place);

    private readonly Part[] parts;

    private LightChoreography(IReadOnlyList<SceneLight> lights, Part[] parts)
    {
        Lights = lights;
        this.parts = parts;
    }

    public IReadOnlyList<SceneLight> Lights { get; }

    public static LightChoreography Of(IReadOnlyList<SceneLight> lights)
    {
        var places = lights
            .Where(light => light.Group is not null && light.Animation.RunsOverAGroup)
            .GroupBy(light => (light.Group, light.Animation.Kind, light.Animation.Around))
            .SelectMany(group => GroupOrder.Of(group.Select(light => (light.Id, light.Position)), group.Key.Around))
            .GroupBy(place => place.Key)
            .ToDictionary(place => place.Key, place => place.First().Value);

        return new LightChoreography(
            lights,
            [.. lights.Select(light => new Part(light, LightAnimator.SeedOf(light.Id), places.GetValueOrDefault(light.Id, GroupPlace.Alone)))]);
    }

    // The same lights with only their looks changed keep the places they had.
    public LightChoreography Following(IReadOnlyList<SceneLight> lights)
    {
        if (lights.Count != parts.Length)
        {
            return Of(lights);
        }

        var followed = new Part[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var (was, now) = (parts[index].Light, lights[index]);
            if (was.Id != now.Id
                || was.Position != now.Position
                || was.Group != now.Group
                || was.Animation.Kind != now.Animation.Kind
                || was.Animation.Around != now.Animation.Around)
            {
                return Of(lights);
            }

            followed[index] = parts[index] with { Light = now };
        }

        return new LightChoreography(lights, followed);
    }

    public GroupPlace PlaceOf(Guid id) => parts.FirstOrDefault(part => part.Light.Id == id) is { Light: not null } part ? part.Place : GroupPlace.Alone;

    public LightFrame[] At(Tempo? tempo, double seconds, bool flashingGranted)
    {
        var frames = new LightFrame[parts.Length];
        for (var index = 0; index < parts.Length; index++)
        {
            var (light, seed, place) = parts[index];
            var stands = new Placement(light.Position, light.Aim, Vector3.One);
            if (light.Motion is { } motion)
            {
                stands = motion.At(stands, tempo, seconds);
            }

            frames[index] = new LightFrame(light.Id, LookOf(light, seed, place, tempo, seconds, flashingGranted), stands.Position, stands.Rotation);
        }

        return frames;
    }

    public static LightLook LookOf(SceneLight light, int seed, GroupPlace place, Tempo? tempo, double seconds, bool flashingGranted)
    {
        var animation = light.Animation;
        var hard = animation.HardEdged && flashingGranted;
        double Cycles(double fastest) =>
            Cadence.CyclesAt(seconds, animation.CyclesPerSecond, animation.Every, tempo, fastest) + (float.IsFinite(animation.Phase) ? animation.Phase : 0f);
        double Steps(double brightnessCyclesPerStep) => Cycles(LightAnimator.MaximumBrightnessCyclesPerSecond / brightnessCyclesPerStep);

        switch (animation.Kind)
        {
            case LightAnimationKind.Flicker or LightAnimationKind.Pulse:
                return LightAnimator.AtCycle(light.Look, animation, Cycles(LightAnimator.MaximumBrightnessCyclesPerSecond), seed, Cadence.IsOnTheBeat(animation.Every, tempo));

            case LightAnimationKind.ColourCycle:
                return LightAnimator.AtCycle(light.Look, animation, Cycles(FastestColourCycle), seed, Cadence.IsOnTheBeat(animation.Every, tempo));

            case LightAnimationKind.Strobe:
                var duty = animation.Duty > 0f ? Math.Clamp(animation.Duty, LightAnimation.ShortestDuty, LightAnimation.LongestDuty) : 0.5f;
                var level = flashingGranted ? Within(Steps(1d)) < duty ? 1f : 0f : LightAnimation.SoftenedStrobeLevel;
                return LightAnimator.Lit(light.Look, animation.Depth, level);

            case LightAnimationKind.Chase:
                var turnsPerStep = 1d / Math.Max(1, animation.Bounces ? place.Count - 1 : place.Count);
                return LightAnimator.Lit(light.Look, animation.Depth, ChaseLevel(animation, place, Steps(turnsPerStep), hard));

            case LightAnimationKind.Pattern:
                var perStep = animation.Pattern == LightPattern.Wave ? 1d / place.Count : 0.5;
                return LightAnimator.Lit(light.Look, animation.Depth, PatternLevel(animation, place, Steps(perStep), hard));

            default:
                return light.Look;
        }
    }

    private static float ChaseLevel(LightAnimation animation, GroupPlace place, double steps, bool hard)
    {
        if (place.Count <= 1)
        {
            return 1f;
        }

        var width = animation.Width > 0f ? Math.Clamp(animation.Width, 0.5f, place.Count) : 1f;
        var step = hard ? Math.Floor(steps) : steps;
        double distance;
        if (animation.Bounces)
        {
            var span = place.Count - 1;
            var along = Wrapped(step, 2 * span);
            distance = Math.Abs(place.Place - (along <= span ? along : 2 * span - along));
        }
        else
        {
            var middle = Wrapped(step, place.Count) - (width - 1f) / 2d;
            var apart = Wrapped(place.Place - middle, place.Count);
            distance = Math.Min(apart, place.Count - apart);
        }

        return hard ? distance < width / 2d ? 1f : 0f : Eased((float)(width / 2d + 0.5 - distance));
    }

    private static float PatternLevel(LightAnimation animation, GroupPlace place, double steps, bool hard)
    {
        var whole = Math.Floor(steps);
        switch (animation.Pattern)
        {
            case LightPattern.Wave:
                var across = Within((steps - place.Place) / place.Count);
                var swell = 0.5f + 0.5f * MathF.Cos((float)across * MathF.Tau);
                return hard ? swell > 0.5f ? 1f : 0f : swell;

            case LightPattern.Random:
                var now = Lot(animation.Seed, (long)whole, place.Place);
                return hard ? now : float.Lerp(now, Lot(animation.Seed, (long)whole + 1, place.Place), Eased((float)(steps - whole)));

            default:
                var side = animation.Pattern == LightPattern.Checker ? place.Cell : place.Place & 1;
                return hard
                    ? Wrapped(whole + side, 2) < 1d ? 1f : 0f
                    : 0.5f + 0.5f * MathF.Cos((float)Wrapped(steps + side, 2) * MathF.PI);
        }
    }

    private static float Lot(uint seed, long step, int place) =>
        LightAnimator.HashToUnit(step, unchecked((int)(seed * 2654435761u) + place * 7919)) < 0.5f ? 1f : 0f;

    private static double Within(double cycles) => cycles - Math.Floor(cycles);

    private static double Wrapped(double value, double length) => value - Math.Floor(value / length) * length;

    private static float Eased(float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return amount * amount * (3f - 2f * amount);
    }
}
