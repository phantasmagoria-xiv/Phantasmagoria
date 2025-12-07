using System.Text.Json;

namespace Phantasmagoria.Core.Scenes;

public static class TableauCodec
{
    private static readonly JsonSerializerOptions Format = new() { IncludeFields = true, WriteIndented = true };

    public static string ToJson(Scene scene) => JsonSerializer.Serialize(scene, Format);

    public static Scene? FromJson(string json)
    {
        try
        {
            var scene = JsonSerializer.Deserialize<Scene>(json, Format);
            return scene is not null && SceneBudget.Admits(scene) ? scene : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
