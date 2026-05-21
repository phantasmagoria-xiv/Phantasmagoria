using System.Text.Json;
using System.Text.Json.Nodes;

namespace Phantasmagoria.Core.Scenes;

// A whole scene kept under a name, to come back to on the stage it was taken on: the environment, the yard area,
// every furnishing, light and effect with its group, name, tag, note and motion, the cues and the tempo.
// A look, by contrast, is an environment only.
public sealed record SceneSnapshot(string Name, Scene Scene)
{
    public const int LongestName = 48;

    public static string? NameFrom(string? typed)
    {
        var name = typed?.Trim();
        return name is { Length: > 0 and <= LongestName } && !name.Any(char.IsControl) ? name : null;
    }

    // Restoring replaces the scene in one edit. While edits are sent live, that edit has to fit in what Lantern takes at once.
    public string? WhyNotRestoredOver(Scene current, bool sentLive)
    {
        if (!SceneBudget.Admits(Scene))
        {
            return "Not restored: the snapshot holds more than a scene may.";
        }

        return sentLive && SceneOps.Between(current, Scene).Count > SceneOps.MostInOneLiveEdit
            ? "Not restored: that is too many changes to send live at once. Turn live editing off, restore, then publish."
            : null;
    }
}

// The snapshots of one stage, as kept in a file on this computer.
public sealed class SnapshotLibrary
{
    public const int Most = 20;

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    private readonly List<SceneSnapshot> snapshots = [];

    public IReadOnlyList<SceneSnapshot> Snapshots => snapshots;

    public SceneSnapshot? Named(string name) =>
        snapshots.Find(snapshot => string.Equals(snapshot.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public string? WhyNotSaved(string? typed) =>
        SceneSnapshot.NameFrom(typed) is not { } name ? "Give the snapshot a name."
        : Named(name) is null && snapshots.Count >= Most ? $"A stage keeps at most {Most} snapshots. Delete one first."
        : null;

    // A snapshot of the same name is replaced.
    public bool Save(string? typed, Scene scene)
    {
        if (WhyNotSaved(typed) is not null || SceneSnapshot.NameFrom(typed) is not { } name)
        {
            return false;
        }

        Remove(name);
        snapshots.Add(new SceneSnapshot(name, scene));
        snapshots.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    public void Remove(string name) =>
        snapshots.RemoveAll(snapshot => string.Equals(snapshot.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public string NextName()
    {
        for (var number = snapshots.Count + 1; ; number++)
        {
            var name = $"Snapshot {number}";
            if (Named(name) is null)
            {
                return name;
            }
        }
    }

    public string ToJson()
    {
        var entries = snapshots.Select(snapshot => (JsonNode)new JsonObject
        {
            ["Name"] = snapshot.Name,
            ["Scene"] = JsonNode.Parse(TableauCodec.ToJson(snapshot.Scene)),
        });
        return new JsonArray([.. entries]).ToJsonString(Format);
    }

    // What cannot be read as a named scene within a scene's limits is left out; a damaged file reads as no snapshots.
    public static SnapshotLibrary FromJson(string json)
    {
        var library = new SnapshotLibrary();
        try
        {
            foreach (var entry in (JsonNode.Parse(json) as JsonArray ?? []).OfType<JsonObject>())
            {
                if (entry["Name"] is JsonValue named
                    && named.TryGetValue<string>(out var name)
                    && entry["Scene"] is JsonObject scene
                    && TableauCodec.FromJson(scene.ToJsonString()) is { } read)
                {
                    library.Save(name, read);
                }
            }
        }
        catch (JsonException)
        {
        }

        return library;
    }
}
