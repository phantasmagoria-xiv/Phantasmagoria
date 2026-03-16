using System.Numerics;

namespace Phantasmagoria.Core.Lights;

public readonly record struct GroupPlace(int Place, int Count, int Cell)
{
    public static readonly GroupPlace Alone = new(0, 1, 0);
}

// The order a group's lights are taken in, worked out from their resting places alone so every client agrees.
// As a line: along the direction the group is most spread out in over the floor, counted from its west end
// (from its north end when it runs north to south, and west to east when it is spread evenly, as a square is),
// or from the bottom when the lights are stacked.
// Lights within a quarter yalm along that direction share a column, and a column is taken from one side to the other.
// As a ring: clockwise seen from above, starting due east of the group's centre.
// Cell is the colour of the light's square on a chequerboard laid over the columns and rows.
public static class GroupOrder
{
    public const float SameColumnWithin = 0.25f;
    private const double StackedWithin = 1e-6;
    private const double EvenlySpreadWithin = 1e-4;

    public static IReadOnlyDictionary<Guid, GroupPlace> Of(IEnumerable<(Guid Id, Vector3 Position)> lights, bool around)
    {
        var members = lights.OrderBy(member => member.Id).ToArray();
        if (members.Length == 0)
        {
            return new Dictionary<Guid, GroupPlace>();
        }

        var centreX = members.Sum(member => (double)member.Position.X) / members.Length;
        var centreZ = members.Sum(member => (double)member.Position.Z) / members.Length;
        return around ? AsARing(members, centreX, centreZ) : AsALine(members, centreX, centreZ);
    }

    private static Dictionary<Guid, GroupPlace> AsARing((Guid Id, Vector3 Position)[] members, double centreX, double centreZ)
    {
        var ordered = members
            .Select(member =>
            {
                var (east, south) = (member.Position.X - centreX, member.Position.Z - centreZ);
                var angle = Math.Atan2(south, east);
                return (member.Id, Angle: angle < 0d ? angle + Math.Tau : angle, Distance: east * east + south * south);
            })
            .OrderBy(member => member.Angle)
            .ThenBy(member => member.Distance)
            .ThenBy(member => member.Id)
            .ToArray();
        return Enumerable.Range(0, ordered.Length).ToDictionary(place => ordered[place].Id, place => new GroupPlace(place, ordered.Length, place & 1));
    }

    private static Dictionary<Guid, GroupPlace> AsALine((Guid Id, Vector3 Position)[] members, double centreX, double centreZ)
    {
        double eastSpread = 0d, southSpread = 0d, together = 0d;
        foreach (var (_, position) in members)
        {
            var (east, south) = (position.X - centreX, position.Z - centreZ);
            eastSpread += east * east;
            southSpread += south * south;
            together += east * south;
        }

        var stacked = eastSpread + southSpread < StackedWithin;
        var evenlySpread = Math.Max(Math.Abs(2d * together), Math.Abs(eastSpread - southSpread)) < EvenlySpreadWithin * (eastSpread + southSpread);
        var heading = evenlySpread ? 0d : 0.5 * Math.Atan2(2d * together, eastSpread - southSpread);
        var (alongEast, alongSouth) = (Math.Cos(heading), Math.Sin(heading));

        var placed = members
            .Select(member => (
                member.Id,
                Along: stacked ? member.Position.Y : member.Position.X * alongEast + member.Position.Z * alongSouth,
                Across: stacked ? 0d : member.Position.Z * alongEast - member.Position.X * alongSouth,
                Height: (double)member.Position.Y))
            .ToArray();
        var columns = Bands(placed.Select(member => (member.Id, member.Along)));
        var rows = Bands(placed.Select(member => (member.Id, member.Across)));

        var ordered = placed
            .OrderBy(member => columns[member.Id])
            .ThenBy(member => member.Across)
            .ThenBy(member => member.Height)
            .ThenBy(member => member.Id)
            .ToArray();
        return Enumerable.Range(0, ordered.Length).ToDictionary(
            place => ordered[place].Id,
            place => new GroupPlace(place, ordered.Length, (columns[ordered[place].Id] + rows[ordered[place].Id]) & 1));
    }

    private static Dictionary<Guid, int> Bands(IEnumerable<(Guid Id, double At)> members)
    {
        var bands = new Dictionary<Guid, int>();
        var band = 0;
        double? previous = null;
        foreach (var (id, at) in members.OrderBy(member => member.At).ThenBy(member => member.Id))
        {
            if (previous is { } before && at - before > SameColumnWithin)
            {
                band++;
            }

            bands[id] = band;
            previous = at;
        }

        return bands;
    }
}
