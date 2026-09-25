using System.Numerics;

namespace Phantasmagoria.Core.Environment.Borrowed;

// Another zone's weather at one hour, copied as ordinary channel values: what a guest is sent is numbers, so nobody
// needs that zone's data loaded. Each timeline is read as the game reads it, from the key before the hour to the one
// after, round midnight if need be. Texture and sprite choices are the earlier key's.
//
// Which key field feeds which channel was settled where the game's own values could be checked against the file
// (Empyreum's Snow, from which the Overcast and Snow starters were captured): sky, clouds, snow, fog opacity and wind
// strength. The rest follow the order of the fields and are marked as provisional in the borrowed-looks notes until
// a comparison of a zone with its own file agrees. Ambient light is not borrowed: the game works it out
// from more than the file holds, so the host's own stays.
//
// The particle textures are one list in the game, the same in every zone: snow at 1, an entry with no file at 2, and
// dust_001 to dust_011 from 3. A dust key's sprite counts from that empty entry: 1 is dust_001, the pink petals of
// Floracane and Eternal Bliss, 5 is dust_005, the embers of Heat Waves and Subterrain, and 0 is the entry with no file.
// A weather's effects come as the two slots its effect timeline fills at the hour, for each guest's own weather renderer
// to play. A weather that plays none brings that as well, so the host's own snow stops under a borrowed clear sky.
public static class BorrowedLook
{
    public const uint SnowTexture = 1;
    public const uint FirstDustTexture = 3;
    public const uint LastDustTexture = 13;

    private const float SecondsPerHour = 3600f;

    public static EnvironmentOverride From(EnvWeather weather, float daySeconds, bool withTheHour = false, string? file = null)
    {
        var hour = TimeOfDay.Wrap(daySeconds);
        var look = new EnvironmentOverride(
            Fog: At(weather.Fog, hour, key => key.Time, Fog),
            SkyTextureId: weather.SkyTextureId > 0 ? weather.SkyTextureId : null,
            DayTimeSeconds: withTheHour ? hour : null,
            Sun: At(weather.Lighting, hour, key => key.Time, Sun),
            Stars: At(weather.Stars, hour, key => key.Time, Stars),
            Clouds: At(weather.Clouds, hour, key => key.Time, Clouds),
            Rain: At(weather.Rain, hour, key => key.Time, Rain) ?? NoRain,
            Particles: At(weather.Snow, hour, key => key.Time, (one, other, share) => Particles(one, other, share, SnowTexture))
                ?? At(weather.Dust, hour, key => key.Time, (one, other, share) => DustTextureOf(one.Sprite) is { } texture ? Particles(one, other, share, texture) : NoParticles)
                ?? NoParticles,
            Wind: At(weather.Wind, hour, key => key.Time, Wind),
            Grade: GradeLimits.Enforce(At(weather.Filter, hour, key => key.Time, Grade) ?? GradeLook.Neutral),
            WeatherEffects: EffectsAt(weather, hour),
            Source: file is null ? null : new LookSource(file, weather.WeatherId, hour / SecondsPerHour).Tidied());
        return look;
    }

    public static readonly RainLook NoRain = new(0f, 0f, 1f, 0f, 1f, Vector4.One);

    public static readonly ParticleLook NoParticles = new(0f, 1f, 1f, 1f, 1f, Vector4.One, 0f, 0f, SnowTexture);

    public static uint? DustTextureOf(uint sprite) => sprite <= LastDustTexture - FirstDustTexture + 1 ? FirstDustTexture - 1 + sprite : null;

    // The keys either side of the hour and how far between them it falls. A lone key holds all day.
    internal static TResult? At<TKey, TResult>(IReadOnlyList<TKey> keys, float hour, Func<TKey, float> time, Func<TKey, TKey, float, TResult> blend)
        where TResult : struct
    {
        if (keys.Count == 0)
        {
            return null;
        }

        var after = 0;
        while (after < keys.Count && time(keys[after]) <= hour)
        {
            after++;
        }

        var before = after == 0 ? keys.Count - 1 : after - 1;
        after %= keys.Count;
        var from = time(keys[before]);
        var to = time(keys[after]);
        var span = TimeOfDay.Wrap(to - from);
        var share = span <= 0f ? 0f : Math.Clamp(TimeOfDay.Wrap(hour - from) / span, 0f, 1f);
        return blend(keys[before], keys[after], share);
    }

    // A file outside the weather effect folder is left out of its slot.
    private static WeatherEffectsLook EffectsAt(EnvWeather weather, float hour) =>
        WeatherEffects.At(weather, hour) is { } key
            ? new WeatherEffectsLook(Slot(key.Near), Slot(key.Far))
            {
                FadeSeconds = key.FadeSeconds,
                HiddenUnderRoofs = key.Cover != 0,
                FlashColour = key.Flash.Lit,
                FlashRate = key.FlashRate,
            }.Tidied()
            : new WeatherEffectsLook();

    private static WeatherEffectSlot? Slot(EffectSlot slot) =>
        WeatherEffectSlot.Of(slot.Path) is { } named ? named with { Tint = slot.Tint.Lit, Size = slot.Scale } : null;

    private static FogLook Fog(FogKey one, FogKey other, float share) => new(
        Vector4.Lerp(Translucent(one.Colour), Translucent(other.Colour), share),
        float.Lerp(one.Distance, other.Distance, share),
        float.Lerp(one.Thickness, other.Thickness, share),
        float.Lerp(one.Opacity, other.Opacity, share));

    private static SunLook Sun(LightingKey one, LightingKey other, float share) => new(
        Vector3.Lerp(one.Sunlight.Lit, other.Sunlight.Lit, share),
        Vector3.Lerp(one.Moonlight.Lit, other.Moonlight.Lit, share));

    private static StarLook Stars(StarKey one, StarKey other, float share) => new(
        float.Lerp(one.ConstellationIntensity, other.ConstellationIntensity, share),
        float.Lerp(one.ConstellationCount, other.ConstellationCount, share),
        float.Lerp(one.StarCount, other.StarCount, share),
        float.Lerp(one.GalaxyIntensity, other.GalaxyIntensity, share),
        float.Lerp(one.StarIntensity, other.StarIntensity, share),
        Vector4.Lerp(Translucent(one.Moon), Translucent(other.Moon), share),
        float.Lerp(one.MoonBrightness, other.MoonBrightness, share));

    private static CloudLook Clouds(CloudKey one, CloudKey other, float share) => new(
        Vector3.Lerp(one.Primary.Lit, other.Primary.Lit, share),
        Vector3.Lerp(one.Secondary.Lit, other.Secondary.Lit, share),
        float.Lerp(one.ShadowStop, other.ShadowStop, share),
        float.Lerp(one.Height, other.Height, share),
        one.Texture,
        one.SideTexture);

    private static RainLook Rain(ParticleKey one, ParticleKey other, float share) => new(
        float.Lerp(one.First, other.First, share),
        float.Lerp(one.Second, other.Second, share),
        float.Lerp(one.Third, other.Third, share),
        float.Lerp(one.Fourth, other.Fourth, share),
        float.Lerp(one.Fifth, other.Fifth, share),
        Vector4.Lerp(Translucent(one.Colour), Translucent(other.Colour), share));

    private static ParticleLook Particles(ParticleKey one, ParticleKey other, float share, uint texture) => new(
        float.Lerp(one.First, other.First, share),
        float.Lerp(one.Second, other.Second, share),
        float.Lerp(one.Third, other.Third, share),
        float.Lerp(one.Fourth, other.Fourth, share),
        float.Lerp(one.Fifth, other.Fifth, share),
        Vector4.Lerp(Translucent(one.Colour), Translucent(other.Colour), share),
        float.Lerp(one.Sixth, other.Sixth, share),
        float.Lerp(one.Seventh, other.Seventh, share),
        texture);

    // The file turns the wind by compass degrees from north. The game's direction is in radians from the south.
    private static WindLook Wind(WindKey one, WindKey other, float share) => new(
        Radians(float.Lerp(one.AzimuthDegrees, other.AzimuthDegrees, share)) - MathF.PI,
        Radians(float.Lerp(one.Angle, other.Angle, share)),
        float.Lerp(one.Strength, other.Strength, share));

    private static GradeLook Grade(FilterKey one, FilterKey other, float share) => GradeLook.Mix(Grade(one), Grade(other), share);

    private static GradeLook Grade(FilterKey key) => new(
        key.Hue,
        key.Saturation,
        key.Brightness,
        key.Contrast,
        key.Tint.Rgb,
        key.TintStrength,
        key.Sepia,
        key.Monochrome,
        Crush: key.BlackPoint,
        Gain: 1f - key.WhitePoint);

    private static Vector4 Translucent(EnvColour colour) => new(colour.Lit, colour.Alpha);

    private static float Radians(float degrees) => degrees * MathF.PI / 180f;
}
