using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Effects;

namespace Phantasmagoria.Interop.Effects;

internal enum EffectSource
{
    Status,
    GroundMarker,
    Common,
    Zone,
}

internal sealed record EffectEntry(EffectSource Source, EffectLabel Label, string Path)
{
    public string Name => Label.DisplayName;
}

internal sealed class EffectCatalogue
{
    private readonly IDataManager data;
    private readonly IPluginLog log;
    private readonly Lock gate = new();
    private volatile Shelf shelf;
    private int namingHasBegun;

    public EffectCatalogue(IDataManager data, IPluginLog log, ZoneEffects zones)
    {
        this.data = data;
        this.log = log;

        var fromStatuses = data.GetExcelSheet<Status>()
            .Where(status => status.VFX.IsValid)
            .SelectMany(status => status.VFX.Value.VFX.Select(effect => (
                Name: status.Name.ExtractText(),
                Location: effect.ValueNullable?.Location.ExtractText() ?? string.Empty)))
            .Where(status => status.Name.Length > 0 && status.Location.Length > 0)
            .DistinctBy(status => (status.Name, status.Location))
            .Select(status => new EffectEntry(EffectSource.Status, new EffectLabel(status.Location, usedBy: [status.Name]), CommonEffectPath(status.Location)));

        var fromGroundMarkers = data.GetExcelSheet<Omen>()
            .Select(omen => omen.Path.ExtractText())
            .Where(file => file.Length > 0)
            .Distinct()
            .Select(file => new EffectEntry(EffectSource.GroundMarker, new EffectLabel(file), GroundMarkerPath(file)));

        var fromCommon = data.GetExcelSheet<VFX>()
            .Select(effect => effect.Location.ExtractText())
            .Where(file => file.Length > 0)
            .Distinct()
            .Select(file => new EffectEntry(EffectSource.Common, new EffectLabel(file), CommonEffectPath(file)));

        shelf = new Shelf([.. fromStatuses, .. fromGroundMarkers, .. fromCommon], revision: 0);
        zones.Read(found => Restock(entries => [.. entries, .. found.Select(effect => new EffectEntry(EffectSource.Zone, ZoneEffectLabel.Of(effect.Path, effect.Zones), effect.Path))]));
    }

    // Goes up as the effects are given their names and the zones' effects arrive, so that whoever listed them before can list them again.
    public int Revision => shelf.Revision;

    public int CountFrom(EffectSource source) => shelf.Entries.Count(entry => entry.Source == source);

    public IEnumerable<EffectEntry> Search(EffectSource source, string text, int limit)
    {
        BeginNaming();
        return shelf.Entries
            .Where(entry => entry.Source == source && entry.Label.Matches(text))
            .Where(entry => data.FileExists(entry.Path))
            .Take(limit);
    }

    // The entry as it is now named.
    public EffectEntry Current(EffectEntry entry) =>
        entry.Source != EffectSource.Status && shelf.ByPath.GetValueOrDefault(entry.Path) is { } named && named.Source == entry.Source ? named : entry;

    public string NameOf(string path)
    {
        BeginNaming();
        return shelf.ByPath.GetValueOrDefault(path)?.Name ?? EffectLabel.Tidied(Path.GetFileNameWithoutExtension(path));
    }

    private static string CommonEffectPath(string file) => $"vfx/common/eff/{file}.avfx";

    private static string GroundMarkerPath(string file) => $"vfx/omen/eff/{file}.avfx";

    private void BeginNaming()
    {
        if (Interlocked.Exchange(ref namingHasBegun, 1) == 0)
        {
            Task.Run(NameThem);
        }
    }

    private void NameThem()
    {
        try
        {
            var users = new EffectUsers(data);
            Restock(entries =>
            [
                .. entries.Select(entry => entry.Source switch
                {
                    EffectSource.GroundMarker => entry with { Label = users.GroundMarker(entry.Label.FileName) },
                    EffectSource.Common => entry with { Label = users.CommonEffect(entry.Label.FileName) },
                    _ => entry,
                }),
            ]);
        }
        catch (Exception problem)
        {
            log.Warning(problem, "The effects could not be named, so they keep their file names.");
        }
    }

    // Naming and the zones' effects arrive on their own threads, each changing what the other may have just changed.
    private void Restock(Func<EffectEntry[], EffectEntry[]> change)
    {
        lock (gate)
        {
            shelf = new Shelf(change(shelf.Entries), shelf.Revision + 1);
        }
    }

    private sealed class Shelf
    {
        public Shelf(EffectEntry[] entries, int revision)
        {
            Array.Sort(entries, (one, other) => EffectLabel.NamedFirst(one.Label, other.Label));
            Entries = entries;
            Revision = revision;
            ByPath = new Dictionary<string, EffectEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries.OrderByDescending(entry => entry.Source))
            {
                ByPath.TryAdd(entry.Path, entry);
            }
        }

        public EffectEntry[] Entries { get; }

        public int Revision { get; }

        public Dictionary<string, EffectEntry> ByPath { get; }
    }
}
