namespace Phantasmagoria.Core.Scenes;

public static class SceneBudget
{
    public const int Furnishings = 400;
    public const int Lights = 24;
    public const int Effects = 48;

    public static bool Admits(Scene scene) =>
        scene.Furnishings.Count <= Furnishings
        && scene.Lights.Count <= Lights
        && scene.Effects.Count <= Effects
        && scene.MovingFurnishings() <= Motion.MostMovingFurnishings
        && Cues.CueLimits.Admit(scene.Cues);
}
