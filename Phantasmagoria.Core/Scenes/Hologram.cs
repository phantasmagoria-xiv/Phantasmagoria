namespace Phantasmagoria.Core.Scenes;

// A furnishing drawn see-through. A flickering one shimmers and briefly fades further now and then, worked out from the
// show clock so that every guest sees the same flicker at the same moment.
public readonly record struct Hologram(float SeeThrough, bool Flickers)
{
    public const float Least = 0.1f;
    public const float Most = 0.9f;
    public const float Usual = 0.5f;

    private const double DropEverySeconds = 3.7;
    private const double DropLastsFraction = 0.05;
    private const float DropDepth = 0.3f;

    public static Hologram? Of(float seeThrough, bool flickers) =>
        float.IsFinite(seeThrough) && seeThrough > 0f ? new Hologram(Math.Clamp(seeThrough, Least, Most), flickers) : null;

    public float SeeThroughAt(double seconds)
    {
        if (!Flickers)
        {
            return Math.Clamp(SeeThrough, 0f, Most);
        }

        var shimmer = 0.06 * Math.Sin(seconds * Math.Tau * 1.3) + 0.04 * Math.Sin(seconds * Math.Tau * 7.1);
        var drop = seconds / DropEverySeconds % 1d < DropLastsFraction ? DropDepth : 0f;
        return Math.Clamp(SeeThrough + (float)shimmer + drop, 0f, 0.95f);
    }
}
