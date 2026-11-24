using System.Diagnostics;
using Phantasmagoria.Core.Diagnostics;

namespace Phantasmagoria.Diagnostics;

// Times the service's parts each frame for the Diagnostics page: `using var _ = FrameClock.Measure("Lights");`.
internal static class FrameClock
{
    public static FrameTimings Timings { get; } = new();

    public static Measured Measure(string name) => new(name, Stopwatch.GetTimestamp());

    public readonly struct Measured(string name, long started) : IDisposable
    {
        public void Dispose() => Timings.Add(name, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
}
