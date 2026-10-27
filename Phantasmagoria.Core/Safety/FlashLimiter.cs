using System.Numerics;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Core.Safety;

public readonly record struct FlashReport(bool IsSmoothing, float RequestedFlashesPerSecond, float ShownFlashesPerSecond, int LightsHeldBack)
{
    public string Describe() => IsSmoothing || LightsHeldBack > 0
        ? $"slowing flashes ({RequestedFlashesPerSecond:0.#} a second asked for)"
        : $"idle ({RequestedFlashesPerSecond:0.#} a second asked for)";
}

// One watched quantity: where it last turned, which way it is heading, and when it lately made a large opposing change.
// A change is large when it is at least a tenth of the brighter of the two levels, and never less than a tenth of the faintest level that counts.
public sealed class Swing(float level)
{
    private readonly Queue<double> turns = new();
    private int heading;
    private float low = level;
    private float high = level;

    public int TurnsWithin(double now)
    {
        var within = 0;
        foreach (var turn in turns)
        {
            if (turn > now - FlashLimiter.WindowSeconds)
            {
                within++;
            }
        }

        return within;
    }

    public bool Refuses(float next, double now, FlashLimit limit) =>
        limit.IsOn && TurnTowards(next, FlashLimiter.HeldWithin) != 0 && TurnsWithin(now) >= limit.MostLargeChangesPerSecond;

    public bool Follow(float next, double now)
    {
        while (turns.Count > 0 && turns.Peek() <= now - FlashLimiter.WindowSeconds)
        {
            turns.Dequeue();
        }

        var turn = TurnTowards(next, 1f);
        if (turn != 0)
        {
            (heading, low, high) = (turn, next, next);
            turns.Enqueue(now);
            return true;
        }

        low = heading <= 0 ? Math.Min(low, next) : next;
        high = heading >= 0 ? Math.Max(high, next) : next;
        return false;
    }

    private int TurnTowards(float next, float share)
    {
        if (heading <= 0 && next - low >= share * Large(low, next))
        {
            return 1;
        }

        return heading >= 0 && high - next >= share * Large(high, next) ? -1 : 0;
    }

    private static float Large(float one, float other) =>
        FlashLimiter.LargeChange * Math.Max(Math.Max(one, other), FlashLimiter.FaintestThatCounts);
}

// The last thing between the lights and the game. It is given the lights about to be shown this frame, whatever
// decided them, and answers with what may be shown.
//
// Watched for every light, and for all lights added together: brightness (intensity times the colour's luminance)
// and saturated red (intensity times red less green and blue). A flash is two opposing large changes in one of
// them. Under a limit none may make more flashes in any second than the limit says: a change that would be one too
// many is held just short of large until a second has passed since the oldest, and a light asked to flash faster
// is eased to its average level instead of being cut. With no limit, lights flash as they are asked to.
// Limit or none, a light that appears or goes is faded in or out. While two dozen are still fading out, a new
// light waits in the dark.
// Without the viewer's leave for flashing, every change is also given a soft edge.
public sealed class FlashLimiter
{
    public const double WindowSeconds = 1d;
    public const float LargeChange = 0.1f;
    public const float FaintestThatCounts = 1f;
    public const float HeldWithin = 0.95f;
    public const double EntranceSeconds = 0.35;
    public const double SoftEdgeSeconds = 0.15;
    public const int MostLingering = 24;

    private const double LongestLingerSeconds = 2d;
    private const double LongestStepSeconds = 0.25;
    private const double AverageOverSeconds = 1.5;
    private const double CalmsOverSeconds = 0.15;
    private const double QuietBeforeFollowingAgainSeconds = 1d;
    private const double FollowsAgainOverSeconds = 1d;
    private const float HeldSlack = 0.25f;
    private const float Dark = 0.001f;
    private const float BrightestPart = 200f;
    private const int Halvings = 16;

    private static readonly Vector3 Luminance = new(0.2126f, 0.7152f, 0.0722f);

    private sealed class Channel
    {
        public LightFrame Frame;
        public Vector3 Shown;
        public Vector3 Asked;
        public Vector3 Wanted;
        public Vector3 Allowed;
        public Vector3 Average;
        public Vector3 Held;
        public bool HasAverage;
        public float Calm;
        public double Quiet;
        public double Age;
        public double? Gone;
        public Vector3 ShownOnGoing;
        public readonly Swing Brightness = new(0f);
        public readonly Swing Red = new(0f);
        public readonly Swing AskedBrightness = new(0f);
        public readonly Swing AskedRed = new(0f);
    }

    private readonly Dictionary<Guid, Channel> channels = [];
    private readonly List<Channel> showing = [];
    private readonly Swing brightness = new(0f);
    private readonly Swing red = new(0f);
    private readonly Swing askedBrightness = new(0f);
    private readonly Swing askedRed = new(0f);
    private FlashLimit limit;
    private double now;

    public FlashReport Report { get; private set; }

    // Lightning is the game's own: it strikes at random, a few flickers to a strike, every so many seconds. Only that
    // spacing can be held, so without leave it does not strike at all. A strike's own flickers cannot be slowed, so
    // under a limit lower than the usual one it does not strike either.
    public static float LightningSecondsBetweenStrikes(float asked, bool flashingGranted, FlashLimit limit) =>
        flashingGranted && limit is not { IsOn: true, FlashesPerSecond: < FlashLimit.Usual } && asked > 0f && float.IsFinite(asked)
            ? Math.Clamp(asked, Environment.WeatherEffectsLook.SoonestFlashSeconds, Environment.WeatherEffectsLook.LatestFlashSeconds)
            : 0f;

    public static float BrightnessOf(Vector3 light) => Vector3.Dot(light, Luminance);

    public static float RedOf(Vector3 light) => Math.Max(0f, light.X - light.Y - light.Z);

    public static Vector3 LightOf(LightLook look)
    {
        var light = look.Color * look.Intensity;
        return new Vector3(Part(light.X), Part(light.Y), Part(light.Z));
    }

    // Everything shown has gone at once: the lights were hidden or taken away.
    public void Blackout()
    {
        foreach (var (id, channel) in channels.ToArray())
        {
            if (channel.Gone is not null)
            {
                channels.Remove(id);
                continue;
            }

            (channel.Shown, channel.Age) = (Vector3.Zero, 0d);
            channel.Brightness.Follow(0f, now);
            channel.Red.Follow(0f, now);
        }

        brightness.Follow(0f, now);
        red.Follow(0f, now);
    }

    // The answer holds every light asked for, in the order asked, and then any light no longer asked for that is still fading out.
    public IReadOnlyList<LightFrame> Admit(IReadOnlyList<LightFrame> wanted, TimeSpan elapsed, bool flashingGranted, FlashLimit chosen)
    {
        limit = chosen;
        var passed = Math.Max(0d, elapsed.TotalSeconds);
        var step = Math.Min(passed, LongestStepSeconds);
        now += double.IsFinite(passed) ? passed : 0d;

        Gather(wanted, passed, step);
        var (askedLight, askedRedness) = (Vector3.Zero, 0f);
        foreach (var channel in showing)
        {
            channel.AskedBrightness.Follow(BrightnessOf(channel.Asked), now);
            channel.AskedRed.Follow(RedOf(channel.Asked), now);
            askedLight += channel.Asked;
            askedRedness += RedOf(channel.Asked);
        }

        askedBrightness.Follow(BrightnessOf(askedLight), now);
        askedRed.Follow(askedRedness, now);
        var allTooBusy = IsTooBusy(askedBrightness, askedRed);

        foreach (var channel in showing)
        {
            channel.Wanted = Eased(channel, allTooBusy, step);
            if (!flashingGranted)
            {
                channel.Wanted = SoftEdged(channel.Shown, channel.Wanted, step);
            }

            channel.Allowed = Towards(channel.Shown, channel.Wanted, Furthest(channel));
        }

        var together = Furthest(null);
        foreach (var channel in showing)
        {
            channel.Allowed = Towards(channel.Shown, channel.Allowed, together);
            if (Refuses(channel, channel.Allowed))
            {
                channel.Allowed = channel.Shown;
            }
        }

        if (RefusesAllAt(1f))
        {
            foreach (var channel in showing)
            {
                channel.Allowed = channel.Shown;
            }
        }

        return Show(wanted.Count);
    }

    private void Gather(IReadOnlyList<LightFrame> wanted, double passed, double step)
    {
        showing.Clear();
        var staying = 0;
        foreach (var frame in wanted)
        {
            staying += channels.ContainsKey(frame.Id) ? 1 : 0;
        }

        var noRoomForMore = channels.Count - staying >= MostLingering;
        foreach (var frame in wanted)
        {
            if (!channels.TryGetValue(frame.Id, out var channel))
            {
                channels[frame.Id] = channel = new Channel();
            }

            if (showing.Contains(channel))
            {
                continue;
            }

            // While too many lights are still fading out, a new one waits its turn in the dark.
            (channel.Frame, channel.Gone) = (frame, null);
            channel.Age += channel.Age > 0d || !noRoomForMore ? step : 0d;
            channel.Asked = LightOf(frame.Look) * (float)Math.Min(1d, channel.Age / EntranceSeconds);
            showing.Add(channel);
        }

        if (channels.Count == showing.Count)
        {
            return;
        }

        var lingering = new List<(Guid Id, Channel Channel)>();
        foreach (var (id, channel) in channels)
        {
            if (showing.Contains(channel))
            {
                continue;
            }

            if (channel.Gone is null)
            {
                (channel.Gone, channel.ShownOnGoing) = (0d, channel.Shown);
            }
            else
            {
                channel.Gone += passed;
            }

            lingering.Add((id, channel));
        }

        var kept = 0;
        foreach (var (id, channel) in lingering.OrderBy(left => left.Channel.Gone))
        {
            var gone = channel.Gone ?? 0d;
            if (IsDark(channel.Shown) || gone > LongestLingerSeconds || kept >= 2 * MostLingering)
            {
                channels.Remove(id);
                continue;
            }

            kept++;
            channel.Asked = channel.ShownOnGoing * (float)Math.Max(0d, 1d - gone / EntranceSeconds);
            showing.Add(channel);
        }
    }

    // A light asked to change too often is drawn to the level it averages, held still while the average only wavers.
    private Vector3 Eased(Channel channel, bool allTooBusy, double step)
    {
        if (!channel.HasAverage)
        {
            (channel.Average, channel.HasAverage) = (channel.Asked, true);
        }

        channel.Average += (channel.Asked - channel.Average) * (float)(1d - Math.Exp(-step / AverageOverSeconds));
        if (channel.Gone is not null)
        {
            return channel.Asked;
        }

        if (allTooBusy || IsTooBusy(channel.AskedBrightness, channel.AskedRed))
        {
            if (channel.Calm <= 0f)
            {
                channel.Held = channel.Average;
            }

            (channel.Calm, channel.Quiet) = ((float)Math.Min(1d, channel.Calm + step / CalmsOverSeconds), 0d);
        }
        else
        {
            channel.Quiet += step;
            if (channel.Quiet > QuietBeforeFollowingAgainSeconds)
            {
                channel.Calm = (float)Math.Max(0d, channel.Calm - step / FollowsAgainOverSeconds);
            }
        }

        if (channel.Calm <= 0f)
        {
            return channel.Asked;
        }

        var apart = channel.Average - channel.Held;
        var slack = HeldSlack * Math.Max(Math.Max(Brightest(channel.Average), Brightest(channel.Held)), Dark);
        var farthest = Math.Max(Math.Abs(apart.X), Math.Max(Math.Abs(apart.Y), Math.Abs(apart.Z)));
        if (farthest > slack)
        {
            channel.Held = channel.Average - apart * (slack / farthest);
        }

        return Vector3.Lerp(channel.Asked, channel.Held, channel.Calm * channel.Calm * (3f - 2f * channel.Calm));
    }

    private bool IsTooBusy(Swing asked, Swing askedForRed) =>
        limit.IsOn && Math.Max(asked.TurnsWithin(now), askedForRed.TurnsWithin(now)) >= limit.MostLargeChangesPerSecond + 2;

    private static Vector3 SoftEdged(Vector3 shown, Vector3 wanted, double step)
    {
        var change = wanted - shown;
        var farthest = Math.Max(Math.Abs(change.X), Math.Max(Math.Abs(change.Y), Math.Abs(change.Z)));
        var most = Math.Max(Math.Max(Brightest(shown), Brightest(wanted)), LargeChange) * (float)(step / SoftEdgeSeconds);
        return farthest <= most ? wanted : shown + change * (most / farthest);
    }

    private bool Refuses(Channel channel, Vector3 light) =>
        channel.Brightness.Refuses(BrightnessOf(light), now, limit) || channel.Red.Refuses(RedOf(light), now, limit);

    private bool RefusesAllAt(float share)
    {
        var (light, redness) = (Vector3.Zero, 0f);
        foreach (var channel in showing)
        {
            var part = Towards(channel.Shown, channel.Allowed, share);
            light += part;
            redness += RedOf(part);
        }

        return brightness.Refuses(BrightnessOf(light), now, limit) || red.Refuses(redness, now, limit);
    }

    // How far towards what is wanted one light, or all of them together, may go. Staying put is always allowed.
    private float Furthest(Channel? one)
    {
        bool RefusesAt(float share) => one is null ? RefusesAllAt(share) : Refuses(one, Towards(one.Shown, one.Wanted, share));

        if (!RefusesAt(1f))
        {
            return 1f;
        }

        var (allowed, refused) = (0f, 1f);
        for (var halving = 0; halving < Halvings; halving++)
        {
            var between = (allowed + refused) / 2f;
            if (RefusesAt(between))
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

    private static Vector3 Towards(Vector3 from, Vector3 to, float share) =>
        share >= 1f ? to : share <= 0f ? from : Vector3.Lerp(from, to, share);

    private IReadOnlyList<LightFrame> Show(int asked)
    {
        var frames = new LightFrame[showing.Count];
        var (light, redness, heldBack, smoothing) = (Vector3.Zero, 0f, 0, false);
        var (mostAsked, mostShown) = (Math.Max(askedBrightness.TurnsWithin(now), askedRed.TurnsWithin(now)), 0);
        for (var index = 0; index < showing.Count; index++)
        {
            var channel = showing[index];
            heldBack += index < asked && channel.Allowed != channel.Wanted ? 1 : 0;
            smoothing |= channel.Calm > 0f;
            channel.Shown = channel.Allowed;
            channel.Brightness.Follow(BrightnessOf(channel.Shown), now);
            channel.Red.Follow(RedOf(channel.Shown), now);
            light += channel.Shown;
            redness += RedOf(channel.Shown);
            mostAsked = Math.Max(mostAsked, Math.Max(channel.AskedBrightness.TurnsWithin(now), channel.AskedRed.TurnsWithin(now)));
            mostShown = Math.Max(mostShown, Math.Max(channel.Brightness.TurnsWithin(now), channel.Red.TurnsWithin(now)));
            frames[index] = Lit(channel.Frame, channel.Shown);
        }

        brightness.Follow(BrightnessOf(light), now);
        red.Follow(redness, now);
        mostShown = Math.Max(mostShown, Math.Max(brightness.TurnsWithin(now), red.TurnsWithin(now)));
        Report = new FlashReport(smoothing, mostAsked / 2f, mostShown / 2f, heldBack);
        return frames;
    }

    private static LightFrame Lit(LightFrame frame, Vector3 light)
    {
        var written = frame.Look.Color * frame.Look.Intensity;
        if (written == light)
        {
            return frame;
        }

        var brightest = Brightest(light);
        return frame with
        {
            Look = brightest > 0f
                ? frame.Look with { Color = light / brightest, Intensity = brightest }
                : frame.Look with { Color = Vector3.Clamp(Clean(frame.Look.Color), Vector3.Zero, Vector3.One), Intensity = 0f },
        };
    }

    private static Vector3 Clean(Vector3 colour) => new(Part(colour.X), Part(colour.Y), Part(colour.Z));

    private static float Part(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, BrightestPart) : 0f;

    private static float Brightest(Vector3 light) => Math.Max(light.X, Math.Max(light.Y, light.Z));

    private static bool IsDark(Vector3 light) => Brightest(light) <= Dark;
}
