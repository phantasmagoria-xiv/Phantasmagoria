namespace Phantasmagoria.Core.Diagnostics;

// How long the service's own work takes each frame, part by part, and the frames where it took long enough to be felt.
public sealed class FrameTimings(int mostSpikes = FrameTimings.SpikesKept)
{
    public const int SpikesKept = 24;
    public const double SpikeMilliseconds = 8d;
    private const double Smoothing = 0.05d;

    private readonly Dictionary<string, Part> parts = new(StringComparer.Ordinal);
    private readonly List<(string Name, double Milliseconds)> thisFrame = [];
    private readonly LinkedList<Spike> spikes = new();

    public sealed record Spike(DateTimeOffset At, double Milliseconds, string Where, IReadOnlyList<(string Name, double Milliseconds)> Worst);

    public sealed class Part(string name)
    {
        public string Name { get; } = name;

        public double Last { get; internal set; }

        public double Average { get; internal set; }

        public double Worst { get; internal set; }
    }

    public IReadOnlyCollection<Part> Parts => parts.Values;

    public IReadOnlyCollection<Spike> Spikes => spikes;

    public double LastFrame { get; private set; }

    public double AverageFrame { get; private set; }

    public void Add(string name, double milliseconds) => thisFrame.Add((name, milliseconds));

    // Closes the frame: folds each part into its running figures and keeps the frame if it was a spike.
    public void EndFrame(DateTimeOffset now, string where)
    {
        var total = 0d;
        var seen = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (name, milliseconds) in thisFrame)
        {
            seen[name] = seen.GetValueOrDefault(name) + milliseconds;
            total += milliseconds;
        }

        foreach (var part in parts.Values)
        {
            Fold(part, seen.GetValueOrDefault(part.Name));
        }

        foreach (var (name, milliseconds) in seen.Where(entry => !parts.ContainsKey(entry.Key)))
        {
            Fold(parts[name] = new Part(name), milliseconds);
        }

        LastFrame = total;
        AverageFrame += (total - AverageFrame) * Smoothing;
        if (total >= SpikeMilliseconds)
        {
            spikes.AddFirst(new Spike(now, total, where, [.. seen.OrderByDescending(entry => entry.Value).Take(4).Select(entry => (entry.Key, entry.Value))]));
            while (spikes.Count > mostSpikes)
            {
                spikes.RemoveLast();
            }
        }

        thisFrame.Clear();
    }

    public void Clear()
    {
        parts.Clear();
        spikes.Clear();
        thisFrame.Clear();
        LastFrame = AverageFrame = 0d;
    }

    private static void Fold(Part part, double milliseconds)
    {
        part.Last = milliseconds;
        part.Average += (milliseconds - part.Average) * Smoothing;
        part.Worst = Math.Max(part.Worst, milliseconds);
    }
}
