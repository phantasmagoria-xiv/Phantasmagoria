using Wire = Phantasmagoria.V1;

namespace Phantasmagoria.Core.Cues;

// A show Lantern is running by itself on the stage, as it last told this host. Times are on Lantern's clock.
public sealed record AutomatedShow(string Title, bool IsHeld, long StartedAtMs, long? NextAtMs, int StepsDone, int Steps, string HeldBy)
{
    // Lantern says none once nothing runs by itself on the stage any more.
    public static AutomatedShow? FromWire(Wire.Automation automation) => automation.State switch
    {
        Wire.AutomationState.Running or Wire.AutomationState.Held => new(
            automation.Title,
            automation.State == Wire.AutomationState.Held,
            automation.StartedAtMs,
            automation.HasNextAtMs ? automation.NextAtMs : null,
            (int)automation.StepsDone,
            (int)automation.Steps,
            automation.HeldBy),
        _ => null,
    };

    public string Headline => IsHeld ? $"{Title} is waiting for you" : $"{Title} is running by itself";

    public string Describe(long nowMs)
    {
        if (IsHeld)
        {
            var who = HeldBy.Length > 0 ? HeldBy : "A host";
            return $"{who} took over. Step {Math.Min(StepsDone + 1, Steps)} of {Steps} waits until the show is handed back, then the rest follows as far apart as planned.";
        }

        return NextAtMs is { } next
            ? $"Step {StepsDone + 1} of {Steps} {Countdown(next - nowMs)}. Firing or stopping a cue by hand takes over."
            : $"All {Steps} steps have played.";
    }

    private static string Countdown(long ms)
    {
        if (ms <= 0)
        {
            return "is starting now";
        }

        var left = TimeSpan.FromMilliseconds(ms);
        return left.TotalHours >= 1 ? $"comes in {(int)left.TotalHours}:{left:mm\\:ss}" : $"comes in {(int)left.TotalMinutes}:{left:ss}";
    }
}
