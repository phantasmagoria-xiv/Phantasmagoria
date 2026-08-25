namespace Phantasmagoria.Core.Scenes;

// A furnishing drawn faded, from 0 (invisible) to 1 (fully there). A flickering one shimmers and briefly fades further
// now and then, worked out from the show clock so that every guest sees the same flicker at the same moment.
public readonly record struct Hologram(float Opacity, bool Flickers)
{
    public const float Usual = 0.5f;

    private const double DropEverySeconds = 3.7;
    private const double DropLastsFraction = 0.05;
    private const float DropDepth = 0.3f;

    public static Hologram? Of(float opacity, bool flickers) => float.IsFinite(opacity) ? new Hologram(Math.Clamp(opacity, 0f, 1f), flickers) : null;

    public float OpacityAt(double seconds)
    {
        if (!Flickers)
        {
            return Math.Clamp(Opacity, 0f, 1f);
        }

        var shimmer = 0.06 * Math.Sin(seconds * Math.Tau * 1.3) + 0.04 * Math.Sin(seconds * Math.Tau * 7.1);
        var drop = seconds / DropEverySeconds % 1d < DropLastsFraction ? DropDepth : 0f;
        return Math.Clamp(Opacity + (float)shimmer - drop, 0f, 1f);
    }
}
