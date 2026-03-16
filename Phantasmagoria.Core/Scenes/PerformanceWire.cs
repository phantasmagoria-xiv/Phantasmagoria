using System.Collections.Immutable;
using System.Numerics;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Lights;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Core.Scenes;

// The tempo, the motions and the newer light animations as a tableau carries them.
// Whatever a scene does not use is not written at all, so a scene that uses none of it keeps the bytes it always had.
internal static class PerformanceWire
{
    public static Wire.Tempo ToWire(Tempo? tempo) => tempo is null
        ? new Wire.Tempo()
        : new Wire.Tempo { BeatsPerMinute = tempo.BeatsPerMinute, AnchorMs = tempo.AnchorMs, BeatsPerBar = (uint)tempo.BeatsPerBar };

    public static Tempo? TempoFrom(Wire.Tempo? tempo) =>
        tempo is null ? null : Tempo.Sound(tempo.BeatsPerMinute, tempo.AnchorMs, tempo.BeatsPerBar <= Tempo.MostBeatsPerBar ? (int)tempo.BeatsPerBar : 0);

    public static Wire.Entity Moving(Motion? motion, Wire.Entity entity)
    {
        if (Motion.Sound(motion) is not { } sound)
        {
            return entity;
        }

        var written = new Wire.Motion
        {
            Kind = sound.Kind switch
            {
                MotionKind.Orbit => Wire.MotionKind.Orbit,
                MotionKind.Bob => Wire.MotionKind.Bob,
                MotionKind.Spin => Wire.MotionKind.Spin,
                _ => Wire.MotionKind.Path,
            },
            CyclesPerSecond = sound.CyclesPerSecond,
            EveryUnit = ToWire(sound.Every.Unit),
            Every = sound.Every.Count,
            Phase = sound.Phase,
            Reversed = sound.Reversed,
            Height = sound.Height,
        };
        if (sound.Centre != Vector3.Zero)
        {
            written.Centre = ToWire(sound.Centre);
        }

        written.Points.AddRange((sound.Points ?? []).Select(ToWire));
        entity.Motion = written;
        return entity;
    }

    public static Motion? MotionOf(Wire.Entity entity)
    {
        if (entity.Motion is not { } motion)
        {
            return null;
        }

        MotionKind? kind = motion.Kind switch
        {
            Wire.MotionKind.Orbit => MotionKind.Orbit,
            Wire.MotionKind.Bob => MotionKind.Bob,
            Wire.MotionKind.Spin => MotionKind.Spin,
            Wire.MotionKind.Path => MotionKind.Path,
            _ => null,
        };
        return kind is null
            ? null
            : Motion.Sound(new Motion(
                kind.Value,
                motion.CyclesPerSecond,
                new BeatSpan(UnitFrom(motion.EveryUnit), motion.Every),
                motion.Phase,
                motion.Reversed,
                motion.Centre is { } centre ? FromWire(centre) : default,
                motion.Height,
                motion.Points.Select(FromWire).ToImmutableList()));
    }

    // A chase, pattern or strobe leaves the older animation field unset, so a build that does not know them shows a steady light.
    public static void Write(LightAnimation animation, Wire.Light light)
    {
        light.Animation = animation.Kind switch
        {
            LightAnimationKind.Flicker => Wire.LightAnimationKind.Flicker,
            LightAnimationKind.Pulse => Wire.LightAnimationKind.Pulse,
            LightAnimationKind.ColourCycle => Wire.LightAnimationKind.ColourCycle,
            _ => Wire.LightAnimationKind.Unspecified,
        };
        light.Act = animation.Kind switch
        {
            LightAnimationKind.Chase => Wire.LightAct.Chase,
            LightAnimationKind.Pattern => Wire.LightAct.Pattern,
            LightAnimationKind.Strobe => Wire.LightAct.Strobe,
            _ => Wire.LightAct.Unspecified,
        };
        light.CyclesPerSecond = animation.CyclesPerSecond;
        light.AnimationDepth = animation.Depth;
        if (animation.Kind == LightAnimationKind.Steady)
        {
            return;
        }

        var sound = LightAnimation.Sound(animation, float.MaxValue);
        light.EveryUnit = ToWire(sound.Every.Unit);
        light.Every = sound.Every.Count;
        light.Phase = sound.Phase;
        light.HardEdged = sound.HardEdged;
        light.Width = sound.Width;
        light.Bounces = sound.Bounces;
        light.Around = sound.Around;
        light.Pattern = sound.Kind != LightAnimationKind.Pattern
            ? Wire.LightPattern.Unspecified
            : sound.Pattern switch
            {
                LightPattern.Checker => Wire.LightPattern.Checker,
                LightPattern.Wave => Wire.LightPattern.Wave,
                LightPattern.Random => Wire.LightPattern.Random,
                _ => Wire.LightPattern.Alternate,
            };
        light.Seed = sound.Seed;
        light.Duty = sound.Duty;
    }

    public static LightAnimation AnimationOf(Wire.Light light, float fastestCyclesPerSecond)
    {
        var kind = light.Act switch
        {
            Wire.LightAct.Chase => LightAnimationKind.Chase,
            Wire.LightAct.Pattern => LightAnimationKind.Pattern,
            Wire.LightAct.Strobe => LightAnimationKind.Strobe,
            _ => light.Animation switch
            {
                Wire.LightAnimationKind.Flicker => LightAnimationKind.Flicker,
                Wire.LightAnimationKind.Pulse => LightAnimationKind.Pulse,
                Wire.LightAnimationKind.ColourCycle => LightAnimationKind.ColourCycle,
                _ => LightAnimationKind.Steady,
            },
        };

        // A steady light keeps the rate and depth it was written with, as it always has.
        var written = new LightAnimation(kind, light.CyclesPerSecond, light.AnimationDepth);
        if (kind == LightAnimationKind.Steady)
        {
            return new LightAnimation(kind, Within(light.CyclesPerSecond, fastestCyclesPerSecond), Within(light.AnimationDepth, 1f));
        }

        return LightAnimation.Sound(
            written with
            {
                Every = new BeatSpan(UnitFrom(light.EveryUnit), light.Every),
                Phase = light.Phase,
                HardEdged = light.HardEdged,
                Width = light.Width,
                Bounces = light.Bounces,
                Around = light.Around,
                Pattern = light.Pattern switch
                {
                    Wire.LightPattern.Checker => LightPattern.Checker,
                    Wire.LightPattern.Wave => LightPattern.Wave,
                    Wire.LightPattern.Random => LightPattern.Random,
                    _ => LightPattern.Alternate,
                },
                Seed = light.Seed,
                Duty = light.Duty,
            },
            fastestCyclesPerSecond);
    }

    private static float Within(float value, float most) => float.IsFinite(value) ? Math.Clamp(value, 0f, most) : 0f;

    private static Wire.BeatUnit ToWire(BeatUnit unit) => unit switch
    {
        BeatUnit.Beats => Wire.BeatUnit.Beats,
        BeatUnit.Bars => Wire.BeatUnit.Bars,
        _ => Wire.BeatUnit.Unspecified,
    };

    private static BeatUnit UnitFrom(Wire.BeatUnit unit) => unit switch
    {
        Wire.BeatUnit.Beats => BeatUnit.Beats,
        Wire.BeatUnit.Bars => BeatUnit.Bars,
        _ => BeatUnit.None,
    };

    private static Wire.Vec3 ToWire(Vector3 vector) => new() { X = vector.X, Y = vector.Y, Z = vector.Z };

    private static Vector3 FromWire(Wire.Vec3 vector) => new(vector.X, vector.Y, vector.Z);
}
