using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Phantasmagoria.Core.Furnishings;

public readonly partial record struct FurnishingModel(FurnishingKind Kind, ushort ModelKey, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ScenePath = null)
{
    public const int LongestScenePath = 160;

    public static FurnishingModel Scenery(string path) => new(FurnishingKind.Scenery, 0, path);

    [JsonIgnore]
    public bool IsScenery => Kind == FurnishingKind.Scenery;

    [JsonIgnore]
    public string SharedGroupPath => Kind switch
    {
        FurnishingKind.Indoor => $"bgcommon/hou/indoor/general/{ModelKey:D4}/asset/fun_b0_m{ModelKey:D4}.sgb",
        FurnishingKind.Outdoor => $"bgcommon/hou/outdoor/general/{ModelKey:D4}/asset/gar_b0_m{ModelKey:D4}.sgb",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
    };

    // Only a path that looks like one of the game's own zone models. Whether it is one is for the catalogue to say.
    public static bool IsAScenePath(string? path) => path is { Length: > 0 and <= LongestScenePath } && ScenePathShape().IsMatch(path);

    [GeneratedRegex(@"^bg/[a-z0-9_]+(/[a-z0-9_.\-]+)+\.mdl$")]
    private static partial Regex ScenePathShape();
}
