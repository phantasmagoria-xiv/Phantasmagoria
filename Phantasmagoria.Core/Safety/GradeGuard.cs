using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Core.Safety;

// The flash limiter's rule for the one thing that covers the whole view. The grade's effect on a mid grey is watched
// for brightness and for saturated red, like a light's. Under a limit no more flashes are let through in any second
// than it says: a change that would be one too many is held just short of large. Without the viewer's leave for
// flashing, a grade never changes faster than a soft fade, however a cue or a zone asks.
public sealed class GradeGuard
{
    public const double SoftFadeSeconds = 0.5;

    private const double LongestStepSeconds = 0.25;
    private const int Halvings = 16;
    private const float Settled = 1e-4f;

    private Swing brightness = new(0f);
    private Swing red = new(0f);
    private GradeLook? shown;
    private FlashLimit limit;
    private double now;

    public GradeLook? Shown => shown;

    // Whether what was last shown is already this grade, so there is nothing to hold back.
    public bool IsSettledOn(GradeLook grade) => shown is { } last && Distance(last, grade) <= Settled;

    // The game's own grade is showing untouched: it is followed, so a later change is judged from where it really is.
    public void Rest(GradeLook grade, TimeSpan elapsed)
    {
        Pass(elapsed);
        Show(grade);
    }

    public GradeLook Admit(GradeLook wanted, TimeSpan elapsed, bool flashingGranted, FlashLimit chosen)
    {
        limit = chosen;
        var step = Pass(elapsed);
        if (shown is not { } from)
        {
            Show(wanted);
            return wanted;
        }

        var target = flashingGranted ? wanted : GradeLook.Mix(from, wanted, Reach(from, wanted, step));
        var share = Furthest(from, target);
        var next = share >= 1f ? target : GradeLook.Mix(from, target, share);
        Show(next);
        return next;
    }

    public void Forget()
    {
        (shown, brightness, red) = (null, new Swing(0f), new Swing(0f));
    }

    private double Pass(TimeSpan elapsed)
    {
        var passed = double.IsFinite(elapsed.TotalSeconds) ? Math.Max(0d, elapsed.TotalSeconds) : 0d;
        now += passed;
        return Math.Min(passed, LongestStepSeconds);
    }

    private void Show(GradeLook grade)
    {
        shown = grade;
        brightness.Follow(GradePreview.BrightnessOf(grade), now);
        red.Follow(GradePreview.RedOf(grade), now);
    }

    private bool Refuses(GradeLook grade) =>
        brightness.Refuses(GradePreview.BrightnessOf(grade), now, limit) || red.Refuses(GradePreview.RedOf(grade), now, limit);

    private float Furthest(GradeLook from, GradeLook to)
    {
        if (!Refuses(to))
        {
            return 1f;
        }

        var (allowed, refused) = (0f, 1f);
        for (var halving = 0; halving < Halvings; halving++)
        {
            var between = (allowed + refused) / 2f;
            if (Refuses(GradeLook.Mix(from, to, between)))
            {
                refused = between;
            }
            else
            {
                allowed = between;
            }
        }

        return allowed;
    }

    // How much of the way a soft fade may go this frame: the whole width of any one member takes SoftFadeSeconds.
    private static float Reach(GradeLook from, GradeLook to, double step)
    {
        var distance = Distance(from, to);
        return distance <= 0f ? 1f : Math.Min(1f, (float)(step / SoftFadeSeconds) / distance);
    }

    private static float Distance(GradeLook one, GradeLook other)
    {
        var widest = 0f;
        void Measure(float a, float b, float width) => widest = Math.Max(widest, Math.Abs(a - b) / width);

        Measure(one.Hue, other.Hue, 2f * GradeLimits.WidestHue);
        Measure(one.Saturation, other.Saturation, 2f);
        Measure(one.Brightness, other.Brightness, GradeLimits.MostBrightness - GradeLimits.LeastBrightness);
        Measure(one.Contrast, other.Contrast, 2f * GradeLimits.MostContrast);
        Measure(one.TintStrength, other.TintStrength, GradeLimits.MostTintStrength);
        Measure(one.Sepia, other.Sepia, 1f);
        Measure(one.Monochrome, other.Monochrome, 1f);
        Measure(one.Crush, other.Crush, GradeLimits.MostCrush);
        Measure(one.Gain, other.Gain, GradeLimits.MostGain);
        if (one.TintStrength > 0f && other.TintStrength > 0f)
        {
            Measure(one.TintColor.X, other.TintColor.X, 1f);
            Measure(one.TintColor.Y, other.TintColor.Y, 1f);
            Measure(one.TintColor.Z, other.TintColor.Z, 1f);
        }

        return widest;
    }
}
