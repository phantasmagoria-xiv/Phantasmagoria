namespace Phantasmagoria.Core.Environment;

public static class TimeOfDay
{
    public const float SecondsPerDay = 86400f;
    public const float SecondsPerHour = 3600f;

    // The hours a host reaches for most, in Eorzea time.
    public static IReadOnlyList<(string Name, float Hour)> Moments { get; } = [("Sunrise", 6f), ("Noon", 12f), ("Sunset", 18f), ("Night", 0f)];

    public static string PartOf(float seconds) => (Wrap(seconds) / SecondsPerHour) switch
    {
        < 5f => "night",
        < 8f => "dawn",
        < 12f => "morning",
        < 17f => "afternoon",
        < 20f => "evening",
        _ => "night",
    };

    public static float Blend(float realSeconds, float targetSeconds, float weight)
    {
        var shortestWayRound = Wrap(targetSeconds - realSeconds + SecondsPerDay / 2f) - SecondsPerDay / 2f;
        return Wrap(realSeconds + shortestWayRound * Math.Clamp(weight, 0f, 1f));
    }

    public static float Wrap(float seconds)
    {
        var wrapped = seconds % SecondsPerDay;
        return wrapped < 0f ? wrapped + SecondsPerDay : wrapped;
    }
}
