using System.Numerics;

namespace Phantasmagoria.Core.Furnishings;

public static class GridFormation
{
    public static IEnumerable<Placement> Around(Vector3 centre, int count, float spacing)
    {
        if (count <= 0)
        {
            yield break;
        }

        var side = (int)Math.Ceiling(Math.Sqrt(count));
        var halfExtent = (side - 1) * spacing / 2f;

        for (var index = 0; index < count; index++)
        {
            var column = index % side;
            var row = index / side;
            var offset = new Vector3(column * spacing - halfExtent, 0f, row * spacing - halfExtent);
            yield return Placement.At(centre + offset);
        }
    }
}
