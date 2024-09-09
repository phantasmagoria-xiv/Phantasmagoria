using System.Text.Json;

namespace Phantasmagoria.Core.Environment;

public sealed record SavedLook(string Name, EnvironmentSample Look);

public sealed class LookLibrary
{
    private static readonly JsonSerializerOptions Format = new() { IncludeFields = true, WriteIndented = true };

    private readonly List<SavedLook> looks = [];

    public IReadOnlyList<SavedLook> Looks => looks;

    public void Save(string name, EnvironmentSample look)
    {
        name = name.Trim();
        if (name.Length == 0)
        {
            return;
        }

        Remove(name);
        looks.Add(new SavedLook(name, look));
        looks.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
    }

    public void Remove(string name) =>
        looks.RemoveAll(look => string.Equals(look.Name, name, StringComparison.OrdinalIgnoreCase));

    public string ToJson() => JsonSerializer.Serialize(looks, Format);

    public static LookLibrary FromJson(string json)
    {
        var library = new LookLibrary();
        try
        {
            foreach (var look in JsonSerializer.Deserialize<List<SavedLook>>(json, Format) ?? [])
            {
                library.Save(look.Name, look.Look);
            }
        }
        catch (JsonException)
        {
        }

        return library;
    }
}
