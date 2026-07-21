using System.Numerics;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Studio;

// What the host set in the inspector for the next item before putting it down. Everything a placing adds takes it.
public sealed record PlacingDraft
{
    public static readonly PlacingDraft Plain = new();

    public string Name { get; init; } = string.Empty;

    // Metres above the spot that was clicked.
    public float Lift { get; init; }

    // Tilt and roll in degrees, on top of the heading the item was put down at.
    public float Tilt { get; init; }

    public float Roll { get; init; }

    public Vector3 Scale { get; init; } = Vector3.One;

    public bool Solid { get; init; }

    public bool IsPlain => this == Plain;

    // Whatever the change added, read as what is in after but not in before, comes out as drafted.
    public Scene Onto(Scene before, Scene after)
    {
        if (IsPlain)
        {
            return after;
        }

        var had = before.Ids();
        var added = after.Ids().Where(id => !had.Contains(id)).ToHashSet();
        if (added.Count == 0)
        {
            return after;
        }

        var name = Name.Trim();
        var tilted = new Orientation(0f, Tilt, Roll).ToQuaternion();
        var drafted = after with
        {
            Furnishings = after.Furnishings.ConvertAll(item => added.Contains(item.Id)
                ? item with
                {
                    Placement = item.Placement with { Rotation = Quaternion.Normalize(item.Placement.Rotation * tilted), Scale = item.Placement.Scale * Scale },
                    Collides = item.Collides || (Solid && item.Model.CanCollide),
                    Name = name.Length > 0 ? name : item.Name,
                }
                : item),
            Lights = after.Lights.ConvertAll(item => added.Contains(item.Id) && name.Length > 0 ? item with { Name = name } : item),
            Effects = after.Effects.ConvertAll(item => added.Contains(item.Id) && name.Length > 0 ? item with { Name = name } : item),
        };
        return Lift == 0f ? drafted : drafted.Moved(added, Vector3.UnitY * Lift);
    }
}
