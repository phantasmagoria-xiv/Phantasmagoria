using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Stages;

// A marker floats over the middle of each Projection Anchor nearby, so it can be found from a little way off. It is seen
// only from outside the outline and within reach of the middle, and goes once the player steps on, while the anchor is
// being moved or resized in the Studio, or when the player turns markers off.
public static class AnchorMarker
{
    public const float SeenWithin = 40f;

    public static bool IsShown(SiteAnchor site, Vector3 feet, bool markersAreOn, bool isBeingWorkedOn) =>
        markersAreOn
        && !isBeingWorkedOn
        && !site.IsEnteredAt(feet)
        && AnchorSpacing.Between(site.Position, feet) <= SeenWithin;
}

// What the marker is made of: the soul floating over the middle, with a green glow and its ghostly guise stacked straight
// above it, so the three stand on one spot and bob as one on the one clock. The guise plays from a silenced copy, so
// markers are seen and never heard. The one place to change how markers look.
public static class AnchorMarkerPrefab
{
    public const string Name = "Projection Anchor";
    public const ushort LostSoul = 1196;
    public const float FloatsAbove = 1.2f;
    public const string GhostlyGuise = "vfx/common/eff/m0565_stlp_pc0t.avfx";

    public const float GlowAboveTheSoul = 0.393f;
    public const float GuiseAboveTheSoul = 0.677f;
    public static readonly LightLook Glow = new(new Vector3(0f, 0.720f, 0.221f), Intensity: 5f, Range: 7f, FalloffFactor: 1f, ConeAngleDegrees: 45f);
    public static readonly LightAnimation GlowCycle = new(LightAnimationKind.ColourCycle, 0.06f, 1f);
    public static readonly Motion Bob = new(MotionKind.Bob, CyclesPerSecond: 0.12f, Phase: 0f, Height: 0.6f);

    // The marker for this anchor. Its ids follow from the anchor's, so the same marker is the same items each frame.
    public static Scene For(SiteAnchor site)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, site.Footprint.Turn);
        var soulAt = site.Position + new Vector3(0f, FloatsAbove, 0f);
        var soul = new SceneFurnishing(IdOf(site.Id, "soul"), new FurnishingModel(FurnishingKind.Indoor, LostSoul), new Placement(soulAt, turn, Vector3.One))
        {
            Motion = Bob,
            Name = Name,
        };
        var glow = new SceneLight(IdOf(site.Id, "glow"), LightShape.Point, Glow, soulAt + new Vector3(0f, GlowAboveTheSoul, 0f), GlowCycle)
        {
            Motion = Bob,
            Name = Name,
        };
        var guise = new SceneEffect(IdOf(site.Id, "guise"), GhostlyGuise, soulAt + new Vector3(0f, GuiseAboveTheSoul, 0f))
        {
            Rotation = turn,
            Playback = EffectPlayback.Hold,
            Motion = Bob,
            Silenced = true,
            Name = Name,
        };
        return Scene.Empty with { Furnishings = [soul], Lights = [glow], Effects = [guise] };
    }

    private static Guid IdOf(Guid anchor, string part) =>
        new(MD5.HashData([.. anchor.ToByteArray(), .. Encoding.UTF8.GetBytes(part)]));
}
