using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Serialization;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Lights;
using Phantasmagoria.Core.Stages;

namespace Phantasmagoria.Core.Scenes;

public sealed record SceneFurnishing(Guid Id, FurnishingModel Model, Placement Placement, string? Group = null);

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
}

public sealed record SceneEffect(Guid Id, string Path, Vector3 Position, string? Group = null);

public sealed record Scene
{
    public static readonly Scene Empty = new();

    public EnvironmentOverride Environment { get; init; } = EnvironmentOverride.Nothing;

    public ProximityVolume? Reach { get; init; }

    public ImmutableList<SceneFurnishing> Furnishings { get; init; } = [];

    public ImmutableList<SceneLight> Lights { get; init; } = [];

    public ImmutableList<SceneEffect> Effects { get; init; } = [];

    public bool IsEmpty =>
        Environment.IsEmpty && Reach is null && Furnishings.IsEmpty && Lights.IsEmpty && Effects.IsEmpty;
}
