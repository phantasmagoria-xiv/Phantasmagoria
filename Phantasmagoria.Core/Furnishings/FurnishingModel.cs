using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Phantasmagoria.Core.Furnishings;

public readonly partial record struct FurnishingModel(
    FurnishingKind Kind,
    ushort ModelKey,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ScenePath = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Picture = null)
{
    public const int LongestScenePath = 160;

    public static FurnishingModel Scenery(string path) => new(FurnishingKind.Scenery, 0, path);

    public static FurnishingModel Poster(string picture) => new(FurnishingKind.Poster, 0, Picture: picture);

    [JsonIgnore]
    public bool IsScenery => Kind == FurnishingKind.Scenery;

    [JsonIgnore]
    public bool IsPoster => Kind == FurnishingKind.Poster;

    // Housing items are the furnishing stage's; scenery and posters are models we make ourselves and never block anyone.
    [JsonIgnore]
    public bool IsHousingItem => Kind is FurnishingKind.Indoor or FurnishingKind.Outdoor;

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
