using System.Collections.Immutable;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Core.Scenes;

public static class SceneBudget
{
    public const int Furnishings = 512;
    public const int Lights = 64;
    public const int Effects = 128;
    public const int Zones = Environment.ZoneLimits.Zones;

    // Each light that casts shadows draws the room again from where it stands, every frame, for every guest.
    public const int ShadowedLights = 4;
    public static readonly string NoRoomForFurnishings = $"Not added: a scene holds at most {Furnishings} furnishings, counting text, pictures, models and scenery.";
    public const string OverTheLimit = "Not done: the scene would be too full.";

    public static bool Admits(Scene scene) =>
        scene.Furnishings.Count <= Furnishings
        && scene.Lights.Count <= Lights
        && scene.LightsCastingShadows() <= ShadowedLights
        && scene.Effects.Count <= Effects
        && scene.Zones.Count <= Zones
        && scene.MovingFurnishings() <= Motion.MostMovingFurnishings
        && Cues.CueLimits.Admit(scene.Cues);

    // Which limit a scene is over, in words for whoever asked for the edit. Null when the scene is admitted.
    public static string? WhyNotAdmitted(Scene scene) =>
        Admits(scene) ? null
        : scene.Furnishings.Count > Furnishings ? AtMost(Furnishings, "furnishings")
        : scene.Lights.Count > Lights ? AtMost(Lights, "lights")
        : scene.Effects.Count > Effects ? AtMost(Effects, "effects")
        : scene.LightsCastingShadows() > ShadowedLights ? $"Not done: at most {ShadowedLights} lights in a scene can cast shadows."
        : scene.Zones.Count > Zones ? AtMost(Zones, "zones")
        : scene.MovingFurnishings() > Motion.MostMovingFurnishings ? $"Not done: at most {Motion.MostMovingFurnishings} furnishings can move in one scene."
        : Cues.CueLimits.WhyNotAdmitted(scene.Cues) ?? OverTheLimit;

    public static int LightsCastingShadows(this Scene scene) => scene.Lights.Count(light => light.Shadows != LightShadows.None);

    // The first lights that ask for shadows keep them. Any past the budget shine without.
    public static ImmutableList<SceneLight> ShadowsTrimmed(ImmutableList<SceneLight> lights)
    {
        var casting = 0;
        return lights.ConvertAll(light => light.Shadows == LightShadows.None || ++casting <= ShadowedLights ? light : light with { Shadows = LightShadows.None });
    }

    private static string AtMost(int most, string kind) => $"Not done: a scene holds at most {most} {kind}.";

    // Why nothing more of these kinds can be picked up to place, when the scene is already too full to take them.
    public static string? WhyNoRoomFor(Scene scene, int furnishings = 0, int lights = 0, int effects = 0) =>
        furnishings > 0 && scene.Furnishings.Count + furnishings > Furnishings ? Full("furnishings", Furnishings, scene.Furnishings.Count)
        : lights > 0 && scene.Lights.Count + lights > Lights ? Full("lights", Lights, scene.Lights.Count)
        : effects > 0 && scene.Effects.Count + effects > Effects ? Full("effects", Effects, scene.Effects.Count)
        : null;

    public static string? WhyNoRoomForAZone(Scene scene) =>
        scene.Zones.Count >= Zones ? $"A scene holds at most {Zones} zones, and this one has {scene.Zones.Count}." : null;

    private static string Full(string kind, int most, int held) => $"Not picked up: a scene holds at most {most} {kind}, and this one has {held}.";
}
