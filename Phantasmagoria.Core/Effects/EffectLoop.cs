namespace Phantasmagoria.Core.Effects;

// A placed effect is played again each time its turn comes round. Turns are counted on the shared clock,
// so every client starts the effect afresh at the same moment.
public static class EffectLoop
{
    public const int TimelineFramesPerSecond = 30;

    public static readonly TimeSpan UsualPeriod = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan ShortestPeriod = TimeSpan.FromSeconds(2);

    // An effect whose own length is known is played again as it ends, but never left longer than the usual period.
    public static TimeSpan PeriodOf(int? timelineEndFrame) =>
        timelineEndFrame is > 0 and var frames
            ? TimeSpan.FromSeconds(Math.Clamp((double)frames / TimelineFramesPerSecond, ShortestPeriod.TotalSeconds, UsualPeriod.TotalSeconds))
            : UsualPeriod;

    public static long TurnAt(double seconds, TimeSpan period) => (long)Math.Floor(seconds / period.TotalSeconds);
}
