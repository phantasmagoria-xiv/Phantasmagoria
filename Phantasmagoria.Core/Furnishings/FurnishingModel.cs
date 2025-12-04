namespace Phantasmagoria.Core.Furnishings;

public readonly record struct FurnishingModel(FurnishingKind Kind, ushort ModelKey)
{
    public string SharedGroupPath => Kind switch
    {
        FurnishingKind.Indoor => $"bgcommon/hou/indoor/general/{ModelKey:D4}/asset/fun_b0_m{ModelKey:D4}.sgb",
        FurnishingKind.Outdoor => $"bgcommon/hou/outdoor/general/{ModelKey:D4}/asset/gar_b0_m{ModelKey:D4}.sgb",
        _ => throw new ArgumentOutOfRangeException(nameof(Kind)),
    };
}
