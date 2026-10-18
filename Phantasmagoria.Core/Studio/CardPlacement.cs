using System.Numerics;

namespace Phantasmagoria.Core.Studio;

// Where the card of the selection stands in World-first: beside its item, on the right where there is room, held
// inside the area between the capsules and the dock, clear of the open drawers, and never over the item itself.
public static class CardPlacement
{
    public const float Gap = 78f;
    public const float Clearance = 30f;
    public const float LeastMove = 6f;

    // A card taller than this share of the screen keeps its first rows only.
    public const float TallestShare = 0.45f;

    private const float AboveTheItem = 0.38f;
    private const float EaseRate = 22f;

    public static Vector2 Beside(Vector2 item, Vector2 size, ScreenBox safe, IReadOnlyList<ScreenBox> drawers, float gap, float clearance)
    {
        var itself = new ScreenBox(item - new Vector2(clearance), item + new Vector2(clearance));
        var level = item.Y - size.Y * AboveTheItem;
        ScreenBox[] places =
        [
            Held(new Vector2(item.X + gap, level), size, safe),
            Held(new Vector2(item.X - gap - size.X, level), size, safe),
            Held(new Vector2(item.X - size.X / 2f, item.Y - gap - size.Y), size, safe),
            Held(new Vector2(item.X - size.X / 2f, item.Y + gap), size, safe),
        ];
        foreach (var place in places)
        {
            if (!place.Meets(itself) && !drawers.Any(place.Meets))
            {
                return place.Min;
            }
        }

        foreach (var place in places)
        {
            if (!place.Meets(itself))
            {
                return place.Min;
            }
        }

        return places[0].Min;
    }

    // The card eases after its item. With less motion it does not ease: it stays until it would move more than a
    // little, and is then there at once, so it never shivers.
    public static Vector2 Followed(Vector2 shown, Vector2 wanted, float seconds, bool lessMotion, float leastMove) =>
        lessMotion
            ? Vector2.Distance(shown, wanted) > leastMove ? wanted : shown
            : Vector2.Lerp(shown, wanted, 1f - MathF.Exp(-MathF.Max(seconds, 0f) * EaseRate));

    public static bool IsTooTall(float height, float screenHeight) => height > screenHeight * TallestShare;

    private static ScreenBox Held(Vector2 corner, Vector2 size, ScreenBox safe) =>
        ScreenBox.At(Vector2.Clamp(corner, safe.Min, Vector2.Max(safe.Min, safe.Max - size)), size);
}
