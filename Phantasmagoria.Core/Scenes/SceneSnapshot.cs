using System.Text.Json;
using System.Text.Json.Nodes;
using Phantasmagoria.Core.Stages;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Core.Scenes;

// Everything on a stage kept under a name, to come back to on the stage it was taken on, a house or a Projection Anchor:
// the environment, the yard area, every furnishing, light, effect and zone with its group, name, tag, note and motion, the
// cues and the tempo, and how the outliner was arranged: its empty folders, colours, and what was folded, hidden or locked.
public sealed record SceneSnapshot(string Name, Scene Scene)
{
    public const int LongestName = 48;

    public StageOutline Outline { get; init; } = StageOutline.Nothing;

    public static string? NameFrom(string? typed)
    {
        var name = typed?.Trim();
        return name is { Length: > 0 and <= LongestName } && !name.Any(char.IsControl) ? name : null;
    }

    // Opening replaces the stage in one edit. It has to fit what the stage holds, an anchor's stage as much as its size
    // allows, and while edits are sent live, what Lantern takes at once.
    public string? WhyNotRestoredOver(Scene current, bool sentLive, SiteAnchor? site = null)
    {
        if (!SceneBudget.Admits(Scene))
        {
            return "Not opened: the saved stage is bigger than a scene can hold.";
        }

        if (site?.WhyOverBudget(Scene) is { } over)
        {
            return $"Not opened: {char.ToLowerInvariant(over[0])}{over[1..]}";
        }

        return sentLive && SceneOps.Between(current, Scene).Count > SceneOps.MostInOneLiveEdit
            ? "Not opened: too many changes to send live at once. Turn off live editing, open it, then publish."
            : null;
    }

    // How many of its items an anchor would leave out, standing off its outline since the anchor was moved or made smaller.
    public int LeftOffBy(SiteAnchor? site) => site is null ? 0 : site.OffTheStage(Scene).Count();

    // The outline as it should be once opened: nothing hidden or locked that the saved stage doesn't hold.
    public StageOutline OutlineFor(Scene restored)
    {
        var ids = restored.Ids();
        return Outline.Without(id => !ids.Contains(id));
    }

    // The stage as it stands is this saved stage, unchanged.
    public bool IsWornBy(Scene scene) => ReferenceEquals(scene, Scene) || SceneOps.Between(scene, Scene).Count == 0;
}

// The saved stages of one stage, as kept in a file on this computer.
public sealed class SnapshotLibrary
{
    public const int Most = 20;

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    private readonly List<SceneSnapshot> snapshots = [];

    public IReadOnlyList<SceneSnapshot> Snapshots => snapshots;

    public SceneSnapshot? Named(string name) =>
        snapshots.Find(snapshot => string.Equals(snapshot.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    public string? WhyNotSaved(string? typed) =>
        SceneSnapshot.NameFrom(typed) is not { } name ? "Give the saved stage a name."
        : Named(name) is null && snapshots.Count >= Most ? $"A stage keeps at most {Most} saved stages. Delete one first."
        : null;

    // A saved stage of the same name is replaced.
    public bool Save(string? typed, Scene scene, StageOutline? outline = null)
    {
        if (WhyNotSaved(typed) is not null || SceneSnapshot.NameFrom(typed) is not { } name)
        {
            return false;
        }

        Remove(name);
        snapshots.Add(new SceneSnapshot(name, scene) { Outline = outline ?? StageOutline.Nothing });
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
        var entries = snapshots.Select(snapshot =>
        {
            var entry = new JsonObject
            {
                ["Name"] = snapshot.Name,
                ["Scene"] = JsonNode.Parse(TableauCodec.ToJson(snapshot.Scene)),
            };
            if (!snapshot.Outline.IsNothing)
            {
                entry["Outline"] = JsonSerializer.SerializeToNode(snapshot.Outline);
            }

            return (JsonNode)entry;
        });
        return new JsonArray([.. entries]).ToJsonString(Format);
    }

    // What cannot be read as a named scene within a scene's limits is left out. A damaged file reads as no saved stages.
    // One saved before outlines were kept, or with an outline that can't be read, comes back with the outline left as it was.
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
                    library.Save(name, read, OutlineFrom(entry["Outline"]));
                }
            }
        }
        catch (JsonException)
        {
        }

        return library;
    }

    private static StageOutline? OutlineFrom(JsonNode? node)
    {
        try
        {
            return node is JsonObject ? node.Deserialize<StageOutline>()?.Sound() : null;
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
