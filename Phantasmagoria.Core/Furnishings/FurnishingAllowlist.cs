namespace Phantasmagoria.Core.Furnishings;

public readonly record struct ItemProvenance(bool SoldOnTheMarketBoard, bool Crafted, bool SoldByAVendor, bool AwardedForAnAchievement = false);

// The game data has no flag for online-store items, so an item is allowed only when the data shows a way to get it in game.
public static class FurnishingAllowlist
{
    public static bool Admits(ItemProvenance provenance) =>
        provenance.SoldOnTheMarketBoard || provenance.Crafted || provenance.SoldByAVendor || provenance.AwardedForAnAchievement;
}
