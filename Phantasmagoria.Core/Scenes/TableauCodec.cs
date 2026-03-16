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
            scene = scene?.WithPerformanceMadeSound();
            return scene is not null && SceneBudget.Admits(scene) ? WithGroupNamesCleaned(scene) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Scene WithGroupNamesCleaned(Scene scene) => scene.Groups().All(group => GroupName.Clean(group) == group)
        ? scene
        : scene with
        {
            Furnishings = scene.Furnishings.ConvertAll(item => item with { Group = GroupName.Clean(item.Group) }),
            Lights = scene.Lights.ConvertAll(item => item with { Group = GroupName.Clean(item.Group) }),
            Effects = scene.Effects.ConvertAll(item => item with { Group = GroupName.Clean(item.Group) }),
        };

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
