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
            return scene is not null && SceneBudget.Admits(scene) ? scene : null;
        }
        catch (JsonException)
        {
            return null;
        }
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
