using System.Numerics;

namespace Phantasmagoria.Core.Furnishings;

// A patch rather than a grid: each copy is nudged off its grid spot, turned its own way and grown or shrunk a little,
// so a handful of rocks or flowers reads as grown there. The same seed always gives the same patch.
public static class ScatterFormation
{
    public const float SmallestSize = 0.75f;
    public const float LargestSize = 1.3f;
    private const float Nudge = 0.45f;

    public static IEnumerable<Placement> Around(Vector3 centre, int count, float spacing, int seed)
    {
        var random = new Random(seed);
        foreach (var spot in GridFormation.Around(centre, count, spacing))
        {
            var nudge = new Vector3((random.NextSingle() * 2f - 1f) * Nudge * spacing, 0f, (random.NextSingle() * 2f - 1f) * Nudge * spacing);
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, random.NextSingle() * MathF.Tau);
            var size = SmallestSize + random.NextSingle() * (LargestSize - SmallestSize);
            yield return new Placement(spot.Position + nudge, turn, new Vector3(size));
        }
    }
}
