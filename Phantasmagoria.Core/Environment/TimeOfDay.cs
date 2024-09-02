namespace Phantasmagoria.Core.Environment;

public static class TimeOfDay
{
    public const float SecondsPerDay = 86400f;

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
