using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Furnishings;

namespace Phantasmagoria.Interop.Furnishing;

internal sealed record CatalogueEntry(string Name, FurnishingModel Model);

internal sealed class FurnishingCatalogue
{
    private readonly CatalogueEntry[] entries;

    public FurnishingCatalogue(IDataManager data)
    {
        var indoor = data.GetExcelSheet<HousingFurniture>()
            .Select(row => new CatalogueEntry(row.Item.ValueNullable?.Name.ExtractText() ?? string.Empty, new FurnishingModel(FurnishingKind.Indoor, row.ModelKey)));
        var outdoor = data.GetExcelSheet<HousingYardObject>()
            .Select(row => new CatalogueEntry(row.Item.ValueNullable?.Name.ExtractText() ?? string.Empty, new FurnishingModel(FurnishingKind.Outdoor, row.ModelKey)));

        entries = indoor.Concat(outdoor)
            .Where(entry => entry.Name.Length > 0 && entry.Model.ModelKey > 0)
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public string NameOf(FurnishingModel model) =>
        Array.Find(entries, entry => entry.Model == model)?.Name ?? model.SharedGroupPath;

    public IEnumerable<CatalogueEntry> Search(string text, int limit) =>
        entries.Where(entry => entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(limit);
}
