using Dalamud.Plugin.Services;
using Lumina.Excel.GeneratedSheets;

namespace Phantasmagoria.Interop.Effects;

internal enum EffectSource
{
    Status,
    GroundMarker,
    Common,
}

internal sealed record EffectEntry(EffectSource Source, string Name, string Path);

internal sealed class EffectCatalogue
{
    private readonly IDataManager data;
    private readonly EffectEntry[] entries;

    public EffectCatalogue(IDataManager data)
    {
        this.data = data;

        var fromStatuses = data.GetExcelSheet<Status>()!
            .Where(status => status.VFX.Value is not null)
            .SelectMany(status => LoopEffects(status.VFX.Value!).Select(location => (
                Name: status.Name.RawString,
                Location: location)))
            .Where(status => status.Name.Length > 0 && status.Location.Length > 0)
            .Select(status => new EffectEntry(EffectSource.Status, status.Name, CommonEffectPath(status.Location)));

        var fromGroundMarkers = data.GetExcelSheet<Omen>()!
            .Select(omen => omen.Path.RawString)
            .Where(name => name.Length > 0)
            .Select(name => new EffectEntry(EffectSource.GroundMarker, name, $"vfx/omen/eff/{name}.avfx"));

        var fromCommon = data.GetExcelSheet<VFX>()!
            .Select(effect => effect.Location.RawString)
            .Where(name => name.Length > 0)
            .Select(name => new EffectEntry(EffectSource.Common, name, CommonEffectPath(name)));

        entries = fromStatuses.Concat(fromGroundMarkers).Concat(fromCommon)
            .DistinctBy(entry => (entry.Source, entry.Name, entry.Path))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public int CountFrom(EffectSource source) => entries.Count(entry => entry.Source == source);

    public IEnumerable<EffectEntry> Search(EffectSource source, string text, int limit) =>
        entries
            .Where(entry => entry.Source == source && entry.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            .Where(entry => data.FileExists(entry.Path))
            .Take(limit);

    private static IEnumerable<string> LoopEffects(StatusLoopVFX loop) =>
        new[] { loop.VFX, loop.VFX2, loop.VFX3 }.Select(effect => effect.Value?.Location.RawString ?? string.Empty);

    private static string CommonEffectPath(string location) => $"vfx/common/eff/{location}.avfx";
}
