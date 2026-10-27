using System.Collections.Immutable;
using System.Numerics;
using Google.Protobuf;
using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Core.Cues;

// Translates cues and what is playing to and from their form on the wire.
// Reading is forgiving: what this build does not know is left out, and what remains is tidied.
public static class CueWire
{
    public static Wire.Cue ToWire(Cue cue)
    {
        var wire = new Wire.Cue { Id = ToWire(cue.Id), Label = cue.Label, DurationMs = (uint)Math.Max(cue.DurationMs, 0) };
        wire.Tracks.AddRange(cue.Tracks.Select(ToWire));
        return wire;
    }

    public static ImmutableList<Cue> FromWire(IEnumerable<Wire.Cue> cues) =>
        [.. cues.Select(FromWire).OfType<Cue>().DistinctBy(cue => cue.Id)];

    public static Cue? FromWire(Wire.Cue cue) => cue.Id.Length == 16
        ? new Cue(
            GuidFrom(cue.Id),
            cue.Label,
            (int)Math.Min(cue.DurationMs, CueLimits.LongestMs),
            [.. cue.Tracks.Select(FromWire).OfType<CueTrack>()]).TidiedAsReceived()
        : null;

    public static Wire.Playing ToWire(Performance performance)
    {
        var playing = new Wire.Playing();
        foreach (var play in performance.Plays)
        {
            var wire = new Wire.Play { CueId = ToWire(play.CueId), StartedAtMs = play.StartedAtMs, ReleaseMs = (uint)Math.Max(play.ReleaseMs, 0) };
            if (play.ReleasedAtMs is { } released)
            {
                wire.ReleasedAtMs = released;
            }

            playing.Plays.Add(wire);
        }

        return playing;
    }

    public static Performance FromWire(Wire.Playing? playing) => playing is null || playing.Plays.Count == 0
        ? Performance.Nothing
        : new Performance(
        [
            .. playing.Plays
                .Where(play => play.CueId.Length == 16)
                .Select(play => new Play(
                    GuidFrom(play.CueId),
                    play.StartedAtMs,
                    play.HasReleasedAtMs ? play.ReleasedAtMs : null,
                    (int)Math.Min(play.ReleaseMs, CueLimits.LongestReleaseMs))),
        ]);

    private static Wire.Track ToWire(CueTrack track)
    {
        var wire = new Wire.Track { Target = ToWire(track.Target) };
        wire.Keyframes.AddRange(track.Keyframes.Select(keyframe => ToWire(track.Target.ValueKind, keyframe)));
        return wire;
    }

    private static CueTrack? FromWire(Wire.Track track)
    {
        if (track.Target is null || TargetFrom(track.Target) is not { } target)
        {
            return null;
        }

        var keyframes = track.Keyframes
            .Where(keyframe => keyframe.AtMs <= CueLimits.LongestMs)
            .Select(keyframe => ValueFrom(target.ValueKind, keyframe) is { } value
                ? new Keyframe((int)keyframe.AtMs, value, EasingFrom(keyframe.Easing))
                : (Keyframe?)null)
            .OfType<Keyframe>();
        return new CueTrack(target, [.. keyframes]);
    }

    private static Wire.CueTarget ToWire(CueTarget target) => target.Kind switch
    {
        CueTargetKind.Environment => new Wire.CueTarget { Environment = (Wire.EnvironmentChannel)(int)target.Channel },
        CueTargetKind.LightIntensity => new Wire.CueTarget { LightIntensity = ToWire(target.Item) },
        CueTargetKind.LightColour => new Wire.CueTarget { LightColor = ToWire(target.Item) },
        CueTargetKind.ItemShown => new Wire.CueTarget { ItemShown = ToWire(target.Item) },
        CueTargetKind.GroupShown => new Wire.CueTarget { GroupShown = target.Group ?? string.Empty },
        CueTargetKind.FurnishingState => new Wire.CueTarget { FurnishingState = ToWire(target.Item) },
        CueTargetKind.ZoneEnvironment => new Wire.CueTarget
        {
            ZoneEnvironment = new Wire.ZoneChannel { Zone = ToWire(target.Item), Channel = (Wire.EnvironmentChannel)(int)target.Channel },
        },
        CueTargetKind.ZoneStrength => new Wire.CueTarget { ZoneStrength = ToWire(target.Item) },
        CueTargetKind.ZoneCentre => new Wire.CueTarget { ZoneCentre = ToWire(target.Item) },
        CueTargetKind.ZoneExtent => new Wire.CueTarget { ZoneExtent = ToWire(target.Item) },
        CueTargetKind.EffectTint => new Wire.CueTarget { EffectTint = ToWire(target.Item) },
        CueTargetKind.EffectFire => new Wire.CueTarget { EffectFire = ToWire(target.Item) },
        _ => new Wire.CueTarget { HouseLights = true },
    };

    private static CueTarget? TargetFrom(Wire.CueTarget target) => target.OnCase switch
    {
        Wire.CueTarget.OnOneofCase.Environment => CueTarget.Of((EnvironmentChannel)(int)target.Environment),
        Wire.CueTarget.OnOneofCase.LightIntensity when target.LightIntensity.Length == 16 => CueTarget.IntensityOf(GuidFrom(target.LightIntensity)),
        Wire.CueTarget.OnOneofCase.LightColor when target.LightColor.Length == 16 => CueTarget.ColourOf(GuidFrom(target.LightColor)),
        Wire.CueTarget.OnOneofCase.ItemShown when target.ItemShown.Length == 16 => CueTarget.Showing(GuidFrom(target.ItemShown)),
        Wire.CueTarget.OnOneofCase.GroupShown => CueTarget.ShowingGroup(target.GroupShown),
        Wire.CueTarget.OnOneofCase.HouseLights => CueTarget.HouseLights,
        Wire.CueTarget.OnOneofCase.FurnishingState when target.FurnishingState.Length == 16 => CueTarget.StateOf(GuidFrom(target.FurnishingState)),
        Wire.CueTarget.OnOneofCase.ZoneEnvironment when target.ZoneEnvironment.Zone.Length == 16 =>
            CueTarget.OfZone(GuidFrom(target.ZoneEnvironment.Zone), (EnvironmentChannel)(int)target.ZoneEnvironment.Channel),
        Wire.CueTarget.OnOneofCase.ZoneStrength when target.ZoneStrength.Length == 16 => CueTarget.StrengthOf(GuidFrom(target.ZoneStrength)),
        Wire.CueTarget.OnOneofCase.ZoneCentre when target.ZoneCentre.Length == 16 => CueTarget.CentreOf(GuidFrom(target.ZoneCentre)),
        Wire.CueTarget.OnOneofCase.ZoneExtent when target.ZoneExtent.Length == 16 => CueTarget.ExtentOf(GuidFrom(target.ZoneExtent)),
        Wire.CueTarget.OnOneofCase.EffectTint when target.EffectTint.Length == 16 => CueTarget.TintOf(GuidFrom(target.EffectTint)),
        Wire.CueTarget.OnOneofCase.EffectFire when target.EffectFire.Length == 16 => CueTarget.Firing(GuidFrom(target.EffectFire)),
        _ => null,
    };

    private static Wire.Keyframe ToWire(CueValueKind kind, Keyframe keyframe)
    {
        var wire = new Wire.Keyframe { AtMs = (uint)Math.Max(keyframe.AtMs, 0), Easing = ToWire(keyframe.Easing) };
        var amount = keyframe.Value.Amount;
        switch (kind)
        {
            case CueValueKind.Colour:
                wire.Color = new Wire.Color { R = amount.X, G = amount.Y, B = amount.Z, A = amount.W };
                break;
            case CueValueKind.Choice:
                wire.Choice = keyframe.Value.Choice;
                break;
            case CueValueKind.Shown:
                wire.Shown = keyframe.Value.IsShown;
                break;
            case CueValueKind.State:
                wire.State = (uint)keyframe.Value.AsState;
                break;
            case CueValueKind.Point:
                wire.Point = new Wire.Vec3 { X = amount.X, Y = amount.Y, Z = amount.Z };
                break;
            default:
                wire.Number = keyframe.Value.AsNumber;
                break;
        }

        return wire;
    }

    private static CueValue? ValueFrom(CueValueKind kind, Wire.Keyframe keyframe) => (kind, keyframe.ValueCase) switch
    {
        (CueValueKind.Number, Wire.Keyframe.ValueOneofCase.Number) => CueValue.Number(keyframe.Number),
        (CueValueKind.Colour, Wire.Keyframe.ValueOneofCase.Color) =>
            CueValue.Colour(new Vector4(keyframe.Color.R, keyframe.Color.G, keyframe.Color.B, keyframe.Color.A)),
        (CueValueKind.Choice, Wire.Keyframe.ValueOneofCase.Choice) => CueValue.Chosen(keyframe.Choice),
        (CueValueKind.Shown, Wire.Keyframe.ValueOneofCase.Shown) => CueValue.Shown(keyframe.Shown),
        (CueValueKind.State, Wire.Keyframe.ValueOneofCase.State) when keyframe.State < CueLimits.StatesOfAFurnishing => CueValue.InState((int)keyframe.State),
        (CueValueKind.Point, Wire.Keyframe.ValueOneofCase.Point) => CueValue.Point(new Vector3(keyframe.Point.X, keyframe.Point.Y, keyframe.Point.Z)),
        _ => null,
    };

    private static Wire.Easing ToWire(Easing easing) => easing switch
    {
        Easing.EaseIn => Wire.Easing.EaseIn,
        Easing.EaseOut => Wire.Easing.EaseOut,
        Easing.EaseInOut => Wire.Easing.EaseInOut,
        Easing.Step => Wire.Easing.Step,
        _ => Wire.Easing.Linear,
    };

    private static Easing EasingFrom(Wire.Easing easing) => easing switch
    {
        Wire.Easing.EaseIn => Easing.EaseIn,
        Wire.Easing.EaseOut => Easing.EaseOut,
        Wire.Easing.EaseInOut => Easing.EaseInOut,
        Wire.Easing.Step => Easing.Step,
        _ => Easing.Linear,
    };

    private static ByteString ToWire(Guid id) => ByteString.CopyFrom(id.ToByteArray(bigEndian: true));

    private static Guid GuidFrom(ByteString id) => new(id.Span, bigEndian: true);
}
