using System.Collections.Immutable;
using System.Numerics;

namespace Phantasmagoria.Core.Environment;

// The zones of one scene and how much of each the player stands in. Zones are laid on in the order the scene
// lists them, so where two overlap the later one is over the earlier, and every plugin works that out alike.
// Standing somewhere new changes numbers already held and makes nothing, so it can be done every frame.
public sealed class ZoneLayers
{
    public static readonly ZoneLayers None = new([]);

    // A sky, a weather or a texture is taken a little past halfway in and given up a little before halfway out,
    // so someone pacing along that line does not see it flip back and forth.
    private const float TakenFrom = 0.55f;
    private const float GivenUpBelow = 0.45f;
    private const float Halfway = 0.5f;

    private readonly Zone[] zones;
    private readonly LookParts[] parts;
    private readonly float[] weights;
    private readonly bool[] switched;
    private readonly bool[] hasStood;

    public ZoneLayers(ImmutableList<Zone> zones, ZoneLayers? before = null)
    {
        Zones = zones;
        this.zones = [.. zones.Where(zone => !zone.Look.IsEmpty)];
        parts = [.. this.zones.Select(zone => StagedLook.PartsOf(zone.Look))];
        weights = new float[this.zones.Length];
        switched = new bool[this.zones.Length];
        hasStood = new bool[this.zones.Length];

        for (var index = 0; before is not null && index < this.zones.Length; index++)
        {
            var earlier = Array.FindIndex(before.zones, zone => zone.Id == this.zones[index].Id);
            if (earlier >= 0)
            {
                (weights[index], switched[index], hasStood[index]) = (before.weights[earlier], before.switched[earlier], before.hasStood[earlier]);
            }
        }
    }

    public ImmutableList<Zone> Zones { get; }

    public bool IsEmpty => zones.Length == 0;

    // Whether these are the very zones the layers were made from, told without making anything.
    public bool AreOf(ImmutableList<Zone> scene)
    {
        if (ReferenceEquals(scene, Zones))
        {
            return true;
        }

        var same = scene.Count == Zones.Count;
        for (var index = 0; same && index < scene.Count; index++)
        {
            same = ReferenceEquals(scene[index], Zones[index]);
        }

        return same;
    }

    public float WeightOf(Guid id)
    {
        var index = Array.FindIndex(zones, zone => zone.Id == id);
        return index < 0 ? 0f : weights[index];
    }

    public void StandAt(Vector3 position)
    {
        for (var index = 0; index < zones.Length; index++)
        {
            var weight = zones[index].WeightAt(position);
            weights[index] = weight;
            switched[index] = !hasStood[index] ? weight >= Halfway : switched[index] ? weight >= GivenUpBelow : weight >= TakenFrom;
            hasStood[index] = true;
        }
    }

    public void StandNowhere()
    {
        Array.Clear(weights);
        Array.Clear(switched);
        Array.Clear(hasStood);
    }

    public StagedLook Over(StagedLook beneath)
    {
        var staged = beneath;
        for (var index = 0; index < zones.Length; index++)
        {
            staged = staged.Wearing(zones[index].Look, parts[index], weights[index], switched[index]);
        }

        return staged;
    }
}
