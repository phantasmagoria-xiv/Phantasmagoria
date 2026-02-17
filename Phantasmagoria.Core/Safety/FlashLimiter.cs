using System.Numerics;
using Phantasmagoria.Core.Lights;

namespace Phantasmagoria.Core.Safety;

public readonly record struct FlashReport(bool IsSmoothing, float RequestedFlashesPerSecond, float ShownFlashesPerSecond, int LightsHeldBack)
{
    public string Describe() => IsSmoothing || LightsHeldBack > 0
        ? $"smoothing: {RequestedFlashesPerSecond:0.#} flashes/s requested"
        : $"passing: {RequestedFlashesPerSecond:0.#} flashes/s requested";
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

    public bool Refuses(float next, double now) =>
        TurnTowards(next, FlashLimiter.HeldWithin) != 0 && TurnsWithin(now) >= FlashLimiter.MostLargeChangesPerSecond;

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
// them, and none may make more than six large changes, three flashes, in any second. A change that would be the
// seventh is held just short of large until a second has passed since the oldest. A light asked to flash faster
// is eased to its average level instead of being cut, and a light that appears or goes is faded in or out;
// while two dozen are still fading out, a new light waits in the dark.
// Without the viewer's leave for flashing, every change is also given a soft edge.
public sealed class FlashLimiter
{
    public const int MostFlashesPerSecond = 3;
    public const int MostLargeChangesPerSecond = 2 * MostFlashesPerSecond;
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
    private const int LargeChangesThatAreTooMany = MostLargeChangesPerSecond + 2;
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
    private double now;

    public FlashReport Report { get; private set; }

    public static float BrightnessOf(Vector3 light) => Vector3.Dot(light, Luminance);

    public static float RedOf(Vector3 light) => Math.Max(0f, light.X - light.Y - light.Z);
}
