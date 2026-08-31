using System.Numerics;

namespace Phantasmagoria.Core.Stages;

// The open world is cut into squares of 128 yalms for each world, territory and instance. Lantern lists the squares that
// hold an anchor as daily hashes. The plugin checks its own square and the eight around it. An anchor for any instance is
// listed under instance 0, so both are checked.
public readonly record struct AnchorCell(uint WorldId, uint TerritoryType, int Instance, int X, int Z)
{
    public const float Size = 128f;

    public static AnchorCell Of(uint worldId, uint territoryType, int instance, Vector3 at) =>
        new(worldId, territoryType, instance, (int)MathF.Floor(at.X / Size), (int)MathF.Floor(at.Z / Size));

    public string Key => $"world{WorldId}-territory{TerritoryType}-instance{Instance}-cell{X},{Z}";

    public IEnumerable<AnchorCell> AndItsNeighbours()
    {
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                yield return this with { X = X + dx, Z = Z + dz };
            }
        }
    }

    public static IEnumerable<AnchorCell> ToCheck(uint worldId, uint territoryType, int instance, Vector3 at)
    {
        var here = Of(worldId, territoryType, instance, at).AndItsNeighbours();
        return instance == 0 ? here : here.Concat(Of(worldId, territoryType, 0, at).AndItsNeighbours());
    }
}

// An open-world stage is named by its anchor: the scene is kept under "site-" and the anchor's id, and on the live line
// every anchor has the one stage, "site".
public static class SiteKey
{
    public const string StageName = "site";
    private const string Prefix = "site-";

    public static string For(Guid anchorId) => $"{Prefix}{anchorId}";

    public static Guid? AnchorOf(string key) =>
        key.StartsWith(Prefix, StringComparison.Ordinal) && Guid.TryParse(key.AsSpan(Prefix.Length), out var id) ? id : null;
}
