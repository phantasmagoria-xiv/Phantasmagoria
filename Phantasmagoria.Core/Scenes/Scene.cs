using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;
using Phantasmagoria.Core.Beat;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Scenes;

public sealed record SceneFurnishing(Guid Id, FurnishingModel Model, Placement Placement, string? Group = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Motion? Motion { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Tag { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Collides { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Hologram? Hologram { get; init; }

    // Only a dyeable housing item takes one. See FurnishingDye.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Dye { get; init; }

    // The zone whose content it is, shown only to someone standing in that zone. Without one it is on the main stage and always shown.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Zone { get; init; }

    // Set only while a cue holds the furnishing in one of its states. Never stored or sent.
    [JsonIgnore]
    public HeldState? State { get; init; }
}

public sealed record SceneLight(
    Guid Id,
    LightShape Shape,
    LightLook Look,
    Vector3 Position,
    LightAnimation Animation = default,
    Quaternion? Rotation = null,
    string? Group = null)
{
    [JsonIgnore]
    public Quaternion Aim => Rotation ?? LightAim.Down;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Motion? Motion { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Tag { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Gobo { get; init; }

    // A picture the venue's hosts uploaded, named by the hex SHA-256 of the PNG Lantern holds. It is projected in place of Gobo.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Picture { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public LightShadows Shadows { get; init; }

    // The zone whose content it is, shown only to someone standing in that zone. Without one it is on the main stage and always shown.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Zone { get; init; }

    [JsonIgnore]
    public Gobo? Pattern => GoboCatalogue.Takes(Shape) ? GoboCatalogue.Find(Gobo) : null;

    [JsonIgnore]
    public string? ProjectedPicture => GoboCatalogue.Takes(Shape) ? Picture : null;
}

public sealed record SceneEffect(Guid Id, string Path, Vector3 Position, string? Group = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Quaternion? Rotation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EffectLook? Look { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public EffectPlayback Playback { get; init; }

    // How many times cues have fired it so far in the show. Set only on the stage as cues run, never saved or sent.
    [JsonIgnore]
    public int Shots { get; init; }

    // Played from a copy that makes no sound. Set only for what the plugin itself puts on the stage, never saved or sent.
    [JsonIgnore]
    public bool Silenced { get; init; }

    [JsonIgnore]
    public EffectLook Drawn => Look ?? EffectLook.Plain;

    [JsonIgnore]
    public Quaternion Turn => Rotation ?? Quaternion.Identity;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Motion? Motion { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Tag { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    // The zone whose content it is, shown only to someone standing in that zone. Without one it is on the main stage and always shown.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Zone { get; init; }
}

public sealed record Scene
{
    public static readonly Scene Empty = new();

    public EnvironmentOverride Environment { get; init; } = EnvironmentOverride.Nothing;

    public ImmutableList<SceneFurnishing> Furnishings { get; init; } = [];

    public ImmutableList<SceneLight> Lights { get; init; } = [];

    public ImmutableList<SceneEffect> Effects { get; init; } = [];

    public ImmutableList<Cue> Cues { get; init; } = [];

    // In the order they are laid on: where two overlap, the later one is over the earlier.
    public ImmutableList<Zone> Zones { get; init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Tempo? Tempo { get; init; }

    public bool IsEmpty =>
        Tempo is null && Environment.IsEmpty && Furnishings.IsEmpty && Lights.IsEmpty && Effects.IsEmpty && Cues.IsEmpty && Zones.IsEmpty;
}
