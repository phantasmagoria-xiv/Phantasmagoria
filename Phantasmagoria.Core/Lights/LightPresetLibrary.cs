using System.Text.Json;

namespace Phantasmagoria.Core.Lights;

public sealed record SavedLight(string Name, LightShape Shape, LightLook Look, LightAnimation Animation);

// The host's own lights to place again, kept by name like the environment's presets.
public sealed class LightPresetLibrary
{
    private static readonly JsonSerializerOptions Format = new() { IncludeFields = true, WriteIndented = true };

    private readonly List<SavedLight> lights = [];

    public IReadOnlyList<SavedLight> Lights => lights;

    public void Save(SavedLight light)
    {
        light = light with { Name = light.Name.Trim() };
        if (light.Name.Length == 0)
        {
            return;
        }

        Remove(light.Name);
        lights.Add(light);
        lights.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
    }

    public void Remove(string name) =>
        lights.RemoveAll(light => string.Equals(light.Name, name, StringComparison.OrdinalIgnoreCase));

    public string ToJson() => JsonSerializer.Serialize(lights, Format);

    public static LightPresetLibrary FromJson(string json)
    {
        var library = new LightPresetLibrary();
        try
        {
            foreach (var light in JsonSerializer.Deserialize<List<SavedLight>>(json, Format) ?? [])
            {
                library.Save(light);
            }
        }
        catch (JsonException)
        {
        }

        return library;
    }
}
