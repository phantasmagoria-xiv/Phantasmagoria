using System.Diagnostics;
using Phantasmagoria.Core.Beat;

namespace Phantasmagoria.Interop.Staging;

// The moment the show has reached: Lantern's clock where it is known, so everyone watching counts the same beat,
// and this computer's clock until then. It runs smoothly between the clock's whole milliseconds.
internal sealed class ShowTime
{
    private const double FurthestAdrift = 0.002;

    private double ahead = double.NaN;

    public Func<long?> ServerMs { get; set; } = () => null;

    public Tempo? Tempo { get; set; }

    public bool IsShared => ServerMs() is not null;

    public long NowMs => ServerMs() ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public double Seconds
    {
        get
        {
            var told = NowMs / 1000d;
            var running = Stopwatch.GetElapsedTime(0).TotalSeconds;
            if (!(Math.Abs(running + ahead - told) <= FurthestAdrift))
            {
                ahead = told - running;
            }

            return running + ahead;
        }
    }
}
