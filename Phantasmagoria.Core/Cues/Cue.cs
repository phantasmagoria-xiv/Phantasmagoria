using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Cues;

public enum Easing
{
    Linear,
    EaseIn,
    EaseOut,
    EaseInOut,
    Step,
}

public enum CueTargetKind
{
    Environment,
    LightIntensity,
    LightColour,
    ItemShown,
    GroupShown,
    HouseLights,
}

public enum CueValueKind
{
    Number,
    Colour,
    Choice,
    Shown,
}

// What a track changes. An item or group it names need not exist; the track is then ignored.
public readonly record struct CueTarget(
    CueTargetKind Kind,
    EnvironmentChannel Channel = EnvironmentChannel.None,
    Guid Item = default,
    string? Group = null)
{
    public static readonly CueTarget HouseLights = new(CueTargetKind.HouseLights);

    public static CueTarget Of(EnvironmentChannel channel) => new(CueTargetKind.Environment, channel);

    public static CueTarget IntensityOf(Guid light) => new(CueTargetKind.LightIntensity, Item: light);

    public static CueTarget ColourOf(Guid light) => new(CueTargetKind.LightColour, Item: light);

    public static CueTarget Showing(Guid item) => new(CueTargetKind.ItemShown, Item: item);

    public static CueTarget ShowingGroup(string group) => new(CueTargetKind.GroupShown, Group: group);

    [JsonIgnore]
    public CueValueKind ValueKind => Kind switch
    {
        CueTargetKind.Environment => EnvironmentChannels.ValueKindOf(Channel),
        CueTargetKind.LightColour => CueValueKind.Colour,
        CueTargetKind.ItemShown or CueTargetKind.GroupShown => CueValueKind.Shown,
        _ => CueValueKind.Number,
    };

    // Skies, weathers, textures and visibility change at the keyframe; everything else is blended on the way to it.
    [JsonIgnore]
    public bool Switches => ValueKind is CueValueKind.Choice or CueValueKind.Shown;
}

// A number sits in the first part of the amount, a colour fills it, a choice of sky, weather or texture is an id.
public readonly record struct CueValue(Vector4 Amount, uint Choice = 0)
{
    public static CueValue Number(float number) => new(new Vector4(number, 0f, 0f, 0f));

    public static CueValue Colour(Vector4 colour) => new(colour);

    public static CueValue Colour(Vector3 colour) => new(new Vector4(colour, 1f));

    public static CueValue Chosen(uint id) => new(Vector4.Zero, id);

    public static CueValue Shown(bool shown) => Number(shown ? 1f : 0f);

    [JsonIgnore]
    public float AsNumber => Amount.X;

    [JsonIgnore]
    public Vector3 AsOpaqueColour => new(Amount.X, Amount.Y, Amount.Z);

    [JsonIgnore]
    public bool IsShown => Amount.X >= 0.5f;
}

// The easing says how this value is approached from the keyframe before it.
public readonly record struct Keyframe(int AtMs, CueValue Value, Easing Easing = Easing.Linear);

public sealed record CueTrack(CueTarget Target, ImmutableList<Keyframe> Keyframes)
{
    public bool Equals(CueTrack? other) =>
        other is not null && Target == other.Target && Keyframes.SequenceEqual(other.Keyframes);

    public override int GetHashCode() => HashCode.Combine(Target, Keyframes.Count);
}

// A named, timed change. Once it has run, its last values hold until a later cue or a release changes them.
public sealed record Cue(Guid Id, string Label, int DurationMs, ImmutableList<CueTrack> Tracks)
{
    public static Cue Blank(Guid id, string label, int durationMs = 5000) => new Cue(id, label, durationMs, []).Tidied();

    public CueTrack? TrackFor(CueTarget target) => Tracks.Find(track => track.Target == target);

    public bool Equals(Cue? other) =>
        other is not null && Id == other.Id && Label == other.Label && DurationMs == other.DurationMs && Tracks.SequenceEqual(other.Tracks);

    public override int GetHashCode() => HashCode.Combine(Id, Label, DurationMs, Tracks.Count);
}
