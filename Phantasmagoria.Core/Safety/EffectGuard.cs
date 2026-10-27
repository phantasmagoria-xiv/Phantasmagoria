using System.Numerics;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Core.Safety;

// The flash limiter's rule for placed effects, whose tint and opacity cues can swing. What an effect adds to the view
// is taken as its tint times its opacity, and is watched for brightness and for saturated red as a light's would be,
// effect by effect and all of them added together. Under a limit none may make more flashes in any second than it
// says: a change that would be one too many is held just short of large. Without the viewer's leave for flashing,
// a tint or opacity never changes faster than a soft fade, however a cue asks for it.
public sealed class EffectGuard
{
    public const double SoftFadeSeconds = 0.5;

    private const double LongestStepSeconds = 0.25;
    private const int Halvings = 16;

    private sealed class Watched(Vector4 colour)
    {
        public Vector4 Shown = colour;
        public Vector4 Wanted = colour;
        public Vector4 Allowed = colour;
        public readonly Swing Brightness = new(BrightnessOf(colour));
        public readonly Swing Red = new(RedOf(colour));
    }

    private readonly Dictionary<Guid, Watched> watched = [];
    private readonly List<Watched> showing = [];
    private readonly Swing brightness = new(0f);
    private readonly Swing red = new(0f);
    private FlashLimit limit;
    private double now;

    public static float BrightnessOf(Vector4 colour) => FlashLimiter.BrightnessOf(new Vector3(colour.X, colour.Y, colour.Z) * colour.W);

    public static float RedOf(Vector4 colour) => FlashLimiter.RedOf(new Vector3(colour.X, colour.Y, colour.Z) * colour.W);

    // The answer holds every effect asked for, in the order asked. One seen for the first time is shown as it is asked.
    public IReadOnlyList<SceneEffect> Admit(IReadOnlyList<SceneEffect> wanted, TimeSpan elapsed, bool flashingGranted, FlashLimit chosen)
    {
        limit = chosen;
        var passed = double.IsFinite(elapsed.TotalSeconds) ? Math.Max(0d, elapsed.TotalSeconds) : 0d;
        var step = Math.Min(passed, LongestStepSeconds);
        now += passed;

        showing.Clear();
        foreach (var effect in wanted)
        {
            var colour = effect.Drawn.Colour;
            if (!watched.TryGetValue(effect.Id, out var one))
            {
                watched[effect.Id] = one = new Watched(colour);
            }

            one.Wanted = colour;
            showing.Add(one);
        }

        if (watched.Count > showing.Count)
        {
            foreach (var id in watched.Keys.Where(id => !wanted.Any(effect => effect.Id == id)).ToList())
            {
                watched.Remove(id);
            }
        }

        foreach (var one in showing)
        {
            var target = flashingGranted ? one.Wanted : Vector4.Lerp(one.Shown, one.Wanted, Reach(one.Shown, one.Wanted, step));
            one.Allowed = Towards(one.Shown, target, Furthest(one, target));
        }

        if (RefusesAll())
        {
            foreach (var one in showing)
            {
                one.Allowed = one.Shown;
            }
        }

        return Show(wanted);
    }

    private IReadOnlyList<SceneEffect> Show(IReadOnlyList<SceneEffect> wanted)
    {
        SceneEffect[]? held = null;
        var (light, redness) = (0f, 0f);
        for (var index = 0; index < showing.Count; index++)
        {
            var one = showing[index];
            one.Shown = one.Allowed;
            one.Brightness.Follow(BrightnessOf(one.Shown), now);
            one.Red.Follow(RedOf(one.Shown), now);
            light += BrightnessOf(one.Shown);
            redness += RedOf(one.Shown);
            if (one.Shown != one.Wanted)
            {
                held ??= [.. wanted];
                var effect = wanted[index];
                held[index] = effect with
                {
                    Look = effect.Drawn with { Tint = new Vector3(one.Shown.X, one.Shown.Y, one.Shown.Z), Opacity = one.Shown.W },
                };
            }
        }

        brightness.Follow(light, now);
        red.Follow(redness, now);
        return held ?? wanted;
    }

    private bool Refuses(Watched one, Vector4 colour) =>
        one.Brightness.Refuses(BrightnessOf(colour), now, limit) || one.Red.Refuses(RedOf(colour), now, limit);

    private bool RefusesAll()
    {
        var (light, redness) = (0f, 0f);
        foreach (var one in showing)
        {
            light += BrightnessOf(one.Allowed);
            redness += RedOf(one.Allowed);
        }

        return brightness.Refuses(light, now, limit) || red.Refuses(redness, now, limit);
    }

    // How far towards what is wanted the effect may go. Staying put is always allowed.
    private float Furthest(Watched one, Vector4 target)
    {
        if (!Refuses(one, target))
        {
            return 1f;
        }

        var (allowed, refused) = (0f, 1f);
        for (var halving = 0; halving < Halvings; halving++)
        {
            var between = (allowed + refused) / 2f;
            if (Refuses(one, Towards(one.Shown, target, between)))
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

    private static Vector4 Towards(Vector4 from, Vector4 to, float share) =>
        share >= 1f ? to : share <= 0f ? from : Vector4.Lerp(from, to, share);

    // The whole width of the tint, 0 to 2, or of the opacity, 0 to 1, takes SoftFadeSeconds.
    private static float Reach(Vector4 from, Vector4 to, double step)
    {
        var change = Vector4.Abs(to - from);
        var distance = Math.Max(Math.Max(change.X, change.Y), Math.Max(change.Z, change.W * 2f)) / 2f;
        return distance <= 0f ? 1f : Math.Min(1f, (float)(step / SoftFadeSeconds) / distance);
    }
}
