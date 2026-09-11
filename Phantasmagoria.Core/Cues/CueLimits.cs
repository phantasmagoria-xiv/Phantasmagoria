using System.Collections.Immutable;
using System.Numerics;
using System.Text;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Cues;

// The same limits Lantern holds a tableau's cues to.
public static class CueLimits
{
    public const int Cues = 128;
    public const int TracksInACue = 32;
    public const int KeyframesInATrack = 64;
    public const int KeyframesInAll = 8192;
    public const int LongestMs = 60 * 60 * 1000;
    public const int LongestLabel = 48;
    public const int LongestReleaseMs = 60 * 1000;
    public const float BrightestLight = 50f;
    public const int StatesOfAFurnishing = 16;
    public const int FurnishingsHeldInAState = 32;
    public const string UnnamedLabel = "Cue";

    public const string TooManyCues = "Not done: a scene holds at most 128 cues.";
    public const string TooManyTracks = "Not done: a cue holds at most 32 tracks.";
    public const string TooManyKeyframesInATrack = "Not done: a track holds at most 64 keyframes.";
    public const string TooManyKeyframes = "Not done: the cues of a scene hold at most 8192 keyframes between them.";

    // Which of the limits the cues are over, in words. Null when Admit would take them.
    public static string? WhyNotAdmitted(ImmutableList<Cue> cues) =>
        cues.Count > Cues ? TooManyCues
        : cues.Any(cue => cue.Tracks.Count > TracksInACue) ? TooManyTracks
        : cues.Any(cue => cue.Tracks.Any(track => track.Keyframes.Count > KeyframesInATrack)) ? TooManyKeyframesInATrack
        : cues.Sum(cue => cue.Tracks.Sum(track => track.Keyframes.Count)) > KeyframesInAll ? TooManyKeyframes
        : null;

    public static bool Admit(ImmutableList<Cue> cues)
    {
        if (cues.Count > Cues)
        {
            return false;
        }

        var keyframes = 0;
        foreach (var cue in cues)
        {
            if (cue.Tracks.Count > TracksInACue)
            {
                return false;
            }

            foreach (var track in cue.Tracks)
            {
                if (track.Keyframes.Count > KeyframesInATrack)
                {
                    return false;
                }

                keyframes += track.Keyframes.Count;
            }
        }

        return keyframes <= KeyframesInAll;
    }

    // The cue as Lantern would accept it: what cannot be kept is dropped, and what is out of range is brought within it.
    public static Cue Tidied(this Cue cue) => Tidied(cue, LabelFrom(cue.Label));

    // A cue as Lantern sent it. Guests are sent cues without their names, and such a cue stays unnamed.
    public static Cue TidiedAsReceived(this Cue cue) => Tidied(cue, PlainLabel(cue.Label));

    private static Cue Tidied(Cue cue, string label)
    {
        var tracks = (cue.Tracks ?? [])
            .Where(track => track is not null && IsUsable(track.Target))
            .DistinctBy(track => track.Target)
            .Take(TracksInACue)
            .Select(Tidied)
            .ToImmutableList();
        var lastKeyframe = tracks.Count == 0 ? 0 : tracks.Max(track => track.Keyframes.Count == 0 ? 0 : track.Keyframes[^1].AtMs);
        var tidied = new Cue(cue.Id, label, Math.Max(Math.Clamp(cue.DurationMs, 0, LongestMs), lastKeyframe), tracks);
        var wasWhole = cue.Tracks is not null && cue.Tracks.All(track => track?.Keyframes is not null);
        return wasWhole && tidied.Equals(cue) ? cue : tidied;
    }

    public static ImmutableList<Cue> Tidied(ImmutableList<Cue>? cues)
    {
        var tidied = (cues ?? []).Where(cue => cue is not null && cue.Id != Guid.Empty).DistinctBy(cue => cue.Id).Select(Tidied).ToImmutableList();
        return cues is not null && tidied.Count == cues.Count && tidied.Zip(cues).All(pair => ReferenceEquals(pair.First, pair.Second)) ? cues : tidied;
    }

    public static string LabelFrom(string? label) => PlainLabel(label) is { Length: > 0 } plain ? plain : UnnamedLabel;

    private static string PlainLabel(string? label)
    {
        var plain = new StringBuilder();
        foreach (var letter in (label ?? string.Empty).Trim().EnumerateRunes())
        {
            if (!Rune.IsControl(letter) && letter != Rune.ReplacementChar && plain.Length + letter.Utf16SequenceLength <= LongestLabel)
            {
                plain.Append(letter.ToString());
            }
        }

        return plain.ToString().Trim();
    }

    private static bool IsUsable(CueTarget target) => target.Kind switch
    {
        CueTargetKind.Environment => EnvironmentChannels.IsKnown(target.Channel) && target == CueTarget.Of(target.Channel),
        CueTargetKind.LightIntensity or CueTargetKind.LightColour or CueTargetKind.ItemShown or CueTargetKind.FurnishingState =>
            target.Item != Guid.Empty && target == new CueTarget(target.Kind, Item: target.Item),
        CueTargetKind.GroupShown => target.Group is { } group && GroupPath.Clean(group) == group && target == CueTarget.ShowingGroup(group),
        CueTargetKind.HouseLights => target == CueTarget.HouseLights,
        CueTargetKind.ZoneEnvironment => target.Item != Guid.Empty && EnvironmentChannels.IsKnown(target.Channel) && target == CueTarget.OfZone(target.Item, target.Channel),
        CueTargetKind.ZoneStrength or CueTargetKind.ZoneCentre or CueTargetKind.ZoneExtent or CueTargetKind.EffectTint or CueTargetKind.EffectFire =>
            target.Item != Guid.Empty && target == new CueTarget(target.Kind, Item: target.Item),
        _ => false,
    };

    private static CueTrack Tidied(CueTrack track)
    {
        var latestAtEachTime = new SortedDictionary<int, Keyframe>();
        foreach (var keyframe in track.Keyframes ?? [])
        {
            if (IsFinite(keyframe.Value.Amount) && (track.Target.Kind != CueTargetKind.EffectFire || keyframe.Value.IsShown))
            {
                var at = Math.Clamp(keyframe.AtMs, 0, LongestMs);
                latestAtEachTime[at] = new Keyframe(at, Within(track.Target, keyframe.Value), Enum.IsDefined(keyframe.Easing) ? keyframe.Easing : Easing.Linear);
            }
        }

        return new CueTrack(track.Target, [.. latestAtEachTime.Values.Take(KeyframesInATrack)]);
    }

    private static CueValue Within(CueTarget target, CueValue value) => target.ValueKind switch
    {
        CueValueKind.Choice => CueValue.Chosen(target.Channel == EnvironmentChannel.Weather ? Math.Min(value.Choice, byte.MaxValue) : value.Choice),
        CueValueKind.Shown => CueValue.Shown(value.IsShown),
        CueValueKind.State => CueValue.InState(Math.Min(value.AsState, StatesOfAFurnishing - 1)),
        CueValueKind.Point => CueValue.Point(target.Kind == CueTargetKind.ZoneExtent
            ? Vector3.Clamp(Vector3.Abs(value.AsPoint), new Vector3(ZoneLimits.SmallestExtent), new Vector3(ZoneLimits.LargestExtent))
            : Vector3.Clamp(value.AsPoint, new Vector3(-ZoneLimits.FarthestCoordinate), new Vector3(ZoneLimits.FarthestCoordinate))),
        CueValueKind.Colour when target.Kind == CueTargetKind.EffectTint => CueValue.Colour(EffectTintWithin(value.Amount)),
        CueValueKind.Colour => target.Kind == CueTargetKind.LightColour || EnvironmentChannels.HasNoAlpha(target.Channel)
            ? CueValue.Colour(value.AsOpaqueColour)
            : CueValue.Colour(value.Amount),
        _ => CueValue.Number(target switch
        {
            { Kind: CueTargetKind.LightIntensity } => Math.Clamp(value.AsNumber, 0f, BrightestLight),
            { Kind: CueTargetKind.HouseLights or CueTargetKind.ZoneStrength } => Math.Clamp(value.AsNumber, 0f, 1f),
            { Channel: EnvironmentChannel.DayTime } => Math.Clamp(value.AsNumber, 0f, MathF.BitDecrement(TimeOfDay.SecondsPerDay)),
            _ => value.AsNumber,
        }),
    };

    // A tint multiplies the effect's own colours, up to twice over. Its alpha is the effect's opacity.
    private static Vector4 EffectTintWithin(Vector4 colour) =>
        Vector4.Clamp(colour, Vector4.Zero, new Vector4(EffectLook.BrightestTint, EffectLook.BrightestTint, EffectLook.BrightestTint, 1f));

    private static bool IsFinite(Vector4 amount) =>
        float.IsFinite(amount.X) && float.IsFinite(amount.Y) && float.IsFinite(amount.Z) && float.IsFinite(amount.W);
}
