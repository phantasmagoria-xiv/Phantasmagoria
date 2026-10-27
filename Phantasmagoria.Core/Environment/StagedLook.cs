namespace Phantasmagoria.Core.Environment;

[Flags]
public enum LookParts
{
    None = 0,
    Fog = 1 << 0,
    Ambient = 1 << 1,
    Sky = 1 << 2,
    Sun = 1 << 3,
    Stars = 1 << 4,
    Clouds = 1 << 5,
    Rain = 1 << 6,
    Particles = 1 << 7,
    Wind = 1 << 8,
    Time = 1 << 9,
    Weather = 1 << 10,
    Grade = 1 << 11,
    WeatherEffects = 1 << 12,
}

// The environment one player is to be shown at full strength, built up layer by layer from the game's own:
// the scene's, then the zones that player stands in, then what is being performed. Only the parts something
// has spoken for are ever blended into the game. The rest is the game's own, untouched.
public readonly record struct StagedLook(EnvironmentSample Look, LookParts Spoken, float DayTimeSeconds, byte Weather)
{
    // The weather effects to play, taken whole like a weather. None leaves the game's own.
    public WeatherEffectsLook? WeatherEffects { get; init; }

    public static LookParts PartsOf(EnvironmentOverride look) =>
        (look.Fog is null ? LookParts.None : LookParts.Fog)
        | (look.Ambient is null ? LookParts.None : LookParts.Ambient)
        | (look.SkyTextureId is null ? LookParts.None : LookParts.Sky)
        | (look.Sun is null ? LookParts.None : LookParts.Sun)
        | (look.Stars is null ? LookParts.None : LookParts.Stars)
        | (look.Clouds is null ? LookParts.None : LookParts.Clouds)
        | (look.Rain is null ? LookParts.None : LookParts.Rain)
        | (look.Particles is null ? LookParts.None : LookParts.Particles)
        | (look.Wind is null ? LookParts.None : LookParts.Wind)
        | (look.DayTimeSeconds is null ? LookParts.None : LookParts.Time)
        | (look.WeatherId is null ? LookParts.None : LookParts.Weather)
        | (look.Grade is null ? LookParts.None : LookParts.Grade)
        | (look.WeatherEffects is null ? LookParts.None : LookParts.WeatherEffects);

    public bool Speaks(LookParts part) => (Spoken & part) != LookParts.None;

    // Lays a look over this one by a weight. What blends is blended. A sky, a weather, a texture or weather effects are
    // taken once switched.
    public StagedLook Wearing(EnvironmentOverride look, LookParts parts, float weight, bool switched)
    {
        if (weight <= 0f || parts == LookParts.None)
        {
            return this;
        }

        return new StagedLook(
            EnvironmentBlend.Toward(Look, look, weight, switched),
            Spoken | parts,
            look.DayTimeSeconds is { } hour ? weight >= 1f ? hour : TimeOfDay.Blend(DayTimeSeconds, hour, weight) : DayTimeSeconds,
            look.WeatherId is { } weather && switched ? weather : Weather)
        {
            WeatherEffects = look.WeatherEffects is { } effects && switched ? effects : WeatherEffects,
        };
    }
}

// What is being performed, laid over a look that is already staged for one player.
public interface IPerformedLook
{
    StagedLook Over(StagedLook beneath, long timeMs);
}
