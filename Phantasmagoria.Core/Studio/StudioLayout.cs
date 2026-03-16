using System.Collections.Immutable;
using System.Text.Json;

namespace Phantasmagoria.Core.Studio;

// How the player left the studio arranged: where the dividers stand, which panels float as windows of their own, and the snapping steps.
public sealed record StudioLayout(
    float OutlinerShare,
    float BrowserShare,
    ImmutableSortedSet<string> Floating,
    Snapping Snapping)
{
    private const float SmallestShare = 0.1f;
    private const float LargestShare = 0.9f;
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    public static readonly StudioLayout Default = new(0.42f, 0.4f, [], Snapping.Default);

    public bool IsFloating(string panel) => Floating.Contains(panel);

    public StudioLayout Floated(string panel, bool floating) =>
        this with { Floating = floating ? Floating.Add(panel) : Floating.Remove(panel) };

    public string ToJson() => JsonSerializer.Serialize(this, Format);

    public static StudioLayout FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<StudioLayout>(json, Format)?.Sound() ?? Default;
        }
        catch (JsonException)
        {
            return Default;
        }
    }

    private StudioLayout Sound() => new(
        ShareOr(OutlinerShare, Default.OutlinerShare),
        ShareOr(BrowserShare, Default.BrowserShare),
        Floating ?? [],
        Snapping.Sound());

    private static float ShareOr(float share, float otherwise) =>
        float.IsNaN(share) || share <= 0f ? otherwise : Math.Clamp(share, SmallestShare, LargestShare);
}
