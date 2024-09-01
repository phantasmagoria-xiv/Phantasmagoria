using Dalamud.Plugin.Services;

namespace Phantasmagoria.Interop.Atmosphere;

internal sealed class SkyCatalogue(IDataManager data)
{
    private const int HighestSkyIdProbed = 999;

    public IReadOnlyList<uint> SkyIds { get; } = Enumerable.Range(0, HighestSkyIdProbed + 1)
        .Where(id => data.FileExists($"bgcommon/nature/sky/texture/sky_{id:D3}.tex"))
        .Select(id => (uint)id)
        .ToArray();
}
