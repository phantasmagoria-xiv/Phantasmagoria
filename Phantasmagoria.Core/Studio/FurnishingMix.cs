using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// How a scene's furnishings divide between the kinds that share one budget, so a host can see which kind fills it.
public static class FurnishingMix
{
    public static IReadOnlyList<(string Noun, int Count)> Of(Scene scene)
    {
        int items = 0, scenery = 0, text = 0, pictures = 0, models = 0;
        foreach (var furnishing in scene.Furnishings)
        {
            _ = furnishing.Model switch
            {
                { IsText: true } => ++text,
                { IsPoster: true } => ++pictures,
                { IsMade: true } => ++models,
                { IsScenery: true } => ++scenery,
                _ => ++items,
            };
        }

        return [("housing item", items), ("scenery piece", scenery), ("text sign", text), ("picture", pictures), ("model", models)];
    }

    // The kinds in use, like "9 housing items, 3 text signs".
    public static string InWords(Scene scene) =>
        string.Join(", ", Of(scene).Where(kind => kind.Count > 0).Select(kind => Counted.Of(kind.Count, kind.Noun)));
}
