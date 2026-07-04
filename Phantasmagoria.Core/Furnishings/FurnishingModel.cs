using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Phantasmagoria.Core.Furnishings;

public readonly partial record struct FurnishingModel(
    FurnishingKind Kind,
    ushort ModelKey,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ScenePath = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Picture = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Surface = 0)
{
    public const int LongestScenePath = 160;

    // A housing item's surfaces are its models' materials in order. None has more than this.
    public const int MostSurfaces = 64;

    public static FurnishingModel Scenery(string path) => new(FurnishingKind.Scenery, 0, path);

    public static FurnishingModel Poster(string picture) => new(FurnishingKind.Poster, 0, Picture: picture);

    // A housing item with a group picture over one of its surfaces, or plain again.
    public FurnishingModel Covered(string? picture, int surface) => picture is null ? Plain : this with { Picture = picture, Surface = surface };

    [JsonIgnore]
    public FurnishingModel Plain => IsPoster ? this : this with { Picture = null, Surface = 0 };

    [JsonIgnore]
    public bool IsCovered => IsHousingItem && Picture is not null;

    [JsonIgnore]
    public bool IsScenery => Kind == FurnishingKind.Scenery;

    [JsonIgnore]
    public bool IsPoster => Kind == FurnishingKind.Poster;

    // Housing items are the furnishing stage's; scenery and posters are models we make ourselves and never block anyone.
    [JsonIgnore]
    public bool IsHousingItem => Kind is FurnishingKind.Indoor or FurnishingKind.Outdoor;

    // A poster is a picture in the air; anything else may be made solid.
    public bool CanCollide => IsHousingItem || IsScenery;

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
