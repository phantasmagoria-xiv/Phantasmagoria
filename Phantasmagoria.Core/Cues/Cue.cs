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
    FurnishingState,
    ZoneEnvironment,
    ZoneStrength,
    ZoneCentre,
    ZoneExtent,
    EffectTint,
    EffectFire,
}

public enum CueValueKind
{
    Number,
    Colour,
    Choice,
    Shown,
    State,
    Point,
}

// What a track changes. An item, group or zone it names need not exist. The track is then ignored.
// A fire track plays its effect from the start at each keyframe. Every keyframe on one is shown.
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

    public static CueTarget StateOf(Guid furnishing) => new(CueTargetKind.FurnishingState, Item: furnishing);

    public static CueTarget OfZone(Guid zone, EnvironmentChannel channel) => new(CueTargetKind.ZoneEnvironment, channel, zone);

    public static CueTarget StrengthOf(Guid zone) => new(CueTargetKind.ZoneStrength, Item: zone);

    public static CueTarget CentreOf(Guid zone) => new(CueTargetKind.ZoneCentre, Item: zone);

    public static CueTarget ExtentOf(Guid zone) => new(CueTargetKind.ZoneExtent, Item: zone);

    public static CueTarget TintOf(Guid effect) => new(CueTargetKind.EffectTint, Item: effect);

    public static CueTarget Firing(Guid effect) => new(CueTargetKind.EffectFire, Item: effect);

    [JsonIgnore]
    public bool IsOfAZone => Kind is CueTargetKind.ZoneEnvironment or CueTargetKind.ZoneStrength or CueTargetKind.ZoneCentre or CueTargetKind.ZoneExtent;

    [JsonIgnore]
    public bool IsOfAnEffect => Kind is CueTargetKind.EffectTint or CueTargetKind.EffectFire;

    [JsonIgnore]
    public CueValueKind ValueKind => Kind switch
    {
        CueTargetKind.Environment or CueTargetKind.ZoneEnvironment => EnvironmentChannels.ValueKindOf(Channel),
        CueTargetKind.LightColour or CueTargetKind.EffectTint => CueValueKind.Colour,
        CueTargetKind.ItemShown or CueTargetKind.GroupShown or CueTargetKind.EffectFire => CueValueKind.Shown,
        CueTargetKind.FurnishingState => CueValueKind.State,
        CueTargetKind.ZoneCentre or CueTargetKind.ZoneExtent => CueValueKind.Point,
        _ => CueValueKind.Number,
    };

    // Skies, weathers, textures, visibility and a furnishing's state change at the keyframe. Everything else is blended on the way to it.
    [JsonIgnore]
    public bool Switches => ValueKind is CueValueKind.Choice or CueValueKind.Shown or CueValueKind.State;
}

// A number sits in the first part of the amount, a colour fills it, a point takes the first three parts,
// a choice of sky, weather or texture is an id, and a furnishing's state is counted from 0 in the same place.
public readonly record struct CueValue(Vector4 Amount, uint Choice = 0)
{
    public static CueValue Number(float number) => new(new Vector4(number, 0f, 0f, 0f));

    public static CueValue Colour(Vector4 colour) => new(colour);

    public static CueValue Colour(Vector3 colour) => new(new Vector4(colour, 1f));

    public static CueValue Chosen(uint id) => new(Vector4.Zero, id);

    public static CueValue Shown(bool shown) => Number(shown ? 1f : 0f);

    public static CueValue InState(int state) => Chosen((uint)Math.Max(state, 0));

    public static CueValue Point(Vector3 point) => new(new Vector4(point, 0f));

    [JsonIgnore]
    public float AsNumber => Amount.X;

    [JsonIgnore]
    public Vector3 AsOpaqueColour => new(Amount.X, Amount.Y, Amount.Z);

    [JsonIgnore]
    public Vector3 AsPoint => new(Amount.X, Amount.Y, Amount.Z);

    [JsonIgnore]
    public bool IsShown => Amount.X >= 0.5f;

    [JsonIgnore]
    public int AsState => (int)Math.Min(Choice, int.MaxValue);
}

// The state a cue holds a furnishing in, and the moment on Lantern's clock from which it has held it.
public readonly record struct HeldState(int Index, long SinceMs);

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
