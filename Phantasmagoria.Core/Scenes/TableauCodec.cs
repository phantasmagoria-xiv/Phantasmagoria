using System.Text.Json;
using System.Text.Json.Nodes;

namespace Phantasmagoria.Core.Scenes;

public static class TableauCodec
{
    private static readonly JsonSerializerOptions Format = new() { IncludeFields = true, WriteIndented = true };

    public static string ToJson(Scene scene) => JsonSerializer.Serialize(scene, Format);

    public static Scene? FromJson(string json)
    {
        try
        {
            var scene = WithSceneWideAnimationMovedOntoLights(JsonNode.Parse(json)).Deserialize<Scene>(Format);
            scene = scene is null ? null : scene with { Cues = Cues.CueLimits.Tidied(scene.Cues) };
            scene = scene is { Environment: { } environment } ? scene with { Environment = environment.WithWeatherEffectsTidied() } : scene;
            scene = scene?.WithZonesMadeSound();
            scene = scene?.WithPerformanceMadeSound();
            scene = scene?.WithEffectsMadeSound();
            return scene is not null && SceneBudget.Admits(scene) ? WithLabelsCleaned(scene) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Scene WithLabelsCleaned(Scene scene)
    {
        static bool IsClean(string? group, string? name, int tag, string? note) =>
            GroupPath.Clean(group) == group && new ItemLabel(name, tag, note).Tidied() == new ItemLabel(name, tag, note);

        return scene.Furnishings.All(item => IsClean(item.Group, item.Name, item.Tag, item.Note))
            && scene.Lights.All(item => IsClean(item.Group, item.Name, item.Tag, item.Note))
            && scene.Effects.All(item => IsClean(item.Group, item.Name, item.Tag, item.Note))
            && scene.Zones.All(item => IsClean(item.Group, item.Name, item.Tag, item.Note))
            ? scene
            : scene with
            {
                Furnishings = scene.Furnishings.ConvertAll(item =>
                    item with { Group = GroupPath.Clean(item.Group), Name = ItemName.Clean(item.Name), Tag = ColourTag.Clean(item.Tag), Note = ItemNote.Clean(item.Note) }),
                Lights = scene.Lights.ConvertAll(item =>
                    item with { Group = GroupPath.Clean(item.Group), Name = ItemName.Clean(item.Name), Tag = ColourTag.Clean(item.Tag), Note = ItemNote.Clean(item.Note) }),
                Effects = scene.Effects.ConvertAll(item =>
                    item with { Group = GroupPath.Clean(item.Group), Name = ItemName.Clean(item.Name), Tag = ColourTag.Clean(item.Tag), Note = ItemNote.Clean(item.Note) }),
                Zones = scene.Zones.ConvertAll(item =>
                    item with { Group = GroupPath.Clean(item.Group), Name = ItemName.Clean(item.Name), Tag = ColourTag.Clean(item.Tag), Note = ItemNote.Clean(item.Note) }),
            };
    }

    // Tableaux saved before lights had their own animation kept one animation for the whole scene.
    private static JsonNode? WithSceneWideAnimationMovedOntoLights(JsonNode? tableau)
    {
        if (tableau is not JsonObject scene
            || scene["LightAnimation"] is not { } sceneWide
            || scene["Lights"] is not JsonArray lights)
        {
            return tableau;
        }

        foreach (var light in lights.OfType<JsonObject>())
        {
            light["Animation"] ??= sceneWide.DeepClone();
        }

        return tableau;
    }
}
