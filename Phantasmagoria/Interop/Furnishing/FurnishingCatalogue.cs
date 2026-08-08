using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Interop.Furnishing;

internal sealed record CatalogueEntry(string Name, FurnishingModel Model, uint IconId);

internal sealed class FurnishingCatalogue
{
    private readonly CatalogueEntry[] allowed;
    private readonly CatalogueEntry[] keptOut;
    private readonly Dictionary<FurnishingModel, CatalogueEntry> allowedByModel;
    private readonly Dictionary<FurnishingModel, FurnishingStates> statesByModel = [];
    private readonly IDataManager data;

    public FurnishingCatalogue(IDataManager data)
    {
        this.data = data;
        var crafted = data.GetExcelSheet<Recipe>().Select(recipe => recipe.ItemResult.RowId)
            .Concat(data.GetExcelSheet<CompanyCraftSequence>().Select(project => project.ResultItem.RowId))
            .ToHashSet();
        var awarded = data.GetExcelSheet<Achievement>().Select(achievement => achievement.Item.RowId).ToHashSet();
        var vended = ItemsSoldByVendors(data);

        var indoor = data.GetExcelSheet<HousingFurniture>()
            .Select(row => (row.Item.ValueNullable, Model: new FurnishingModel(FurnishingKind.Indoor, row.ModelKey)));
        var outdoor = data.GetExcelSheet<HousingYardObject>()
            .Select(row => (row.Item.ValueNullable, Model: new FurnishingModel(FurnishingKind.Outdoor, row.ModelKey)));

        var known = indoor.Concat(outdoor)
            .Where(furnishing => furnishing.ValueNullable is not null && furnishing.Model.ModelKey > 0)
            .Select(furnishing => (Item: furnishing.ValueNullable!.Value, furnishing.Model))
            .Where(furnishing => !furnishing.Item.Name.IsEmpty)
            .Select(furnishing => (
                Entry: new CatalogueEntry(furnishing.Item.Name.ExtractText(), furnishing.Model, furnishing.Item.Icon),
                Provenance: new ItemProvenance(
                    SoldOnTheMarketBoard: furnishing.Item.ItemSearchCategory.RowId != 0,
                    Crafted: crafted.Contains(furnishing.Item.RowId),
                    SoldByAVendor: vended.Contains(furnishing.Item.RowId),
                    AwardedForAnAchievement: awarded.Contains(furnishing.Item.RowId))))
            .OrderBy(furnishing => furnishing.Entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToLookup(furnishing => FurnishingAllowlist.Admits(furnishing.Provenance), furnishing => furnishing.Entry);

        allowed = [.. known[true]];
        keptOut = [.. known[false]];
        allowedByModel = allowed.DistinctBy(entry => entry.Model).ToDictionary(entry => entry.Model);
    }

    public int AllowedCount => allowed.Length;

    public IReadOnlyList<CatalogueEntry> KeptOut => keptOut;

    // Signs are drawn from the game's own fonts, so any may be shown.
    public bool Allows(FurnishingModel model) => model.IsText || allowedByModel.ContainsKey(model.Plain);

    public Func<string, string?> PictureName { get; set; } = _ => null;

    public Func<string, string?> ModelName { get; set; } = _ => null;

    // Changes whenever pictures' and models' names may have, so the outline is named again.
    public Func<object?> NamesKnown { get; set; } = () => null;

    public string NameOf(FurnishingModel model) =>
        model.IsScenery ? SceneryCatalogue.PrettyName(model.ScenePath ?? "scenery.mdl")
        : model.IsPoster ? model.Picture is { } picture && PictureName(picture) is { } pictureName ? $"Poster “{pictureName}”" : "Poster"
        : model.Text is { } sign ? SignName(sign.Words)
        : model.IsMade ? model.Shape is { } shape && ModelName(shape) is { } modelName ? modelName : "Model"
        : allowedByModel.TryGetValue(model.Plain, out var entry) ? entry.Name : model.SharedGroupPath;

    private static string SignName(string words)
    {
        const int Shortest = 24;
        var first = words.Split('\n')[0].Trim();
        var more = first.Length > Shortest || words.Contains('\n');
        return $"Text \u201c{(first.Length > Shortest ? first[..Shortest] : first)}{(more ? "\u2026" : string.Empty)}\u201d";
    }

    public uint? IconOf(FurnishingModel model) =>
        allowedByModel.TryGetValue(model.Plain, out var entry) ? entry.IconId : null;

    // The states the model's own file says it can be switched between: lit and dark, open and closed.
    public FurnishingStates StatesOf(FurnishingModel model)
    {
        if (!model.IsHousingItem)
        {
            return FurnishingStates.None;
        }

        model = model.Plain;
        if (!statesByModel.TryGetValue(model, out var states))
        {
            statesByModel[model] = states = ReadStatesOf(model);
        }

        return states;
    }

    private FurnishingStates ReadStatesOf(FurnishingModel model)
    {
        try
        {
            return data.GetFile(model.SharedGroupPath) is { } file ? SharedGroupFile.StatesIn(file.Data) : FurnishingStates.None;
        }
        catch (Exception)
        {
            return FurnishingStates.None;
        }
    }

    public IEnumerable<CatalogueEntry> Search(string text, int limit) =>
        allowed.Where(entry => entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit);

    private static HashSet<uint> ItemsSoldByVendors(IDataManager data)
    {
        var forGil = data.GetSubrowExcelSheet<GilShopItem>()
            .SelectMany(shop => shop)
            .Select(listing => listing.Item.RowId);
        var forOtherCurrencies = data.GetExcelSheet<SpecialShop>()
            .SelectMany(shop => shop.Item)
            .SelectMany(listing => listing.ReceiveItems)
            .Select(received => received.Item.RowId);

        return forGil.Concat(forOtherCurrencies).ToHashSet();
    }
}
