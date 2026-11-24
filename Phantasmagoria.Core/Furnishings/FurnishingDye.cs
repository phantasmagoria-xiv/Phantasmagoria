namespace Phantasmagoria.Core.Furnishings;

// One of the game's dyes on a housing item, named by its row in the game's Stain sheet. None leaves the item as it was made.
public static class FurnishingDye
{
    public const int None = 0;

    // The game keeps colours for this many dyes on housing items.
    public const int Most = 200;

    public static int Clean(int dye, FurnishingModel model) => model.IsHousingItem && dye is > None and <= Most ? dye : None;
}
