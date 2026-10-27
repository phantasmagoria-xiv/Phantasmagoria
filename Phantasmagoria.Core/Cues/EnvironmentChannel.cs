using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Core.Cues;

// Numbered as on the wire.
public enum EnvironmentChannel
{
    None = 0,
    FogColor = 1,
    FogDistance = 2,
    FogThickness = 3,
    FogOpacity = 4,
    AmbientColor = 5,
    AmbientSaturation = 6,
    SkyTexture = 7,
    DayTime = 8,
    Weather = 9,
    Sunlight = 10,
    Moonlight = 11,
    ConstellationIntensity = 12,
    ConstellationCount = 13,
    StarCount = 14,
    GalaxyIntensity = 15,
    StarIntensity = 16,
    MoonColor = 17,
    MoonBrightness = 18,
    CloudPrimaryColor = 19,
    CloudSecondaryColor = 20,
    CloudShadowStop = 21,
    CloudHeight = 22,
    CloudTexture = 23,
    CloudSideTexture = 24,
    Raindrops = 25,
    RainIntensity = 26,
    RainWeight = 27,
    RainScatter = 28,
    RainSize = 29,
    RainColor = 30,
    ParticleIntensity = 31,
    ParticleWeight = 32,
    ParticleSpread = 33,
    ParticleSpeed = 34,
    ParticleSize = 35,
    ParticleColor = 36,
    ParticleGlow = 37,
    ParticleSpin = 38,
    ParticleTexture = 39,
    WindDirection = 40,
    WindAngle = 41,
    WindSpeed = 42,
    GradeHue = 43,
    GradeSaturation = 44,
    GradeBrightness = 45,
    GradeContrast = 46,
    GradeTint = 47,
    GradeTintStrength = 48,
    GradeSepia = 49,
    GradeMonochrome = 50,
    GradeCrush = 51,
    GradeGain = 52,
}

// The game's own environment as last seen, which a cue starts from where the tableau leaves a group alone.
public readonly record struct RealEnvironment(EnvironmentSample Look, float DayTimeSeconds = 0f);

public static class EnvironmentChannels
{
    public static readonly IReadOnlyList<EnvironmentChannel> All =
        [.. Enum.GetValues<EnvironmentChannel>().Where(channel => channel != EnvironmentChannel.None)];

    public static bool IsKnown(EnvironmentChannel channel) => channel != EnvironmentChannel.None && Enum.IsDefined(channel);

    public static CueValueKind ValueKindOf(EnvironmentChannel channel) => channel switch
    {
        EnvironmentChannel.FogColor
            or EnvironmentChannel.AmbientColor
            or EnvironmentChannel.Sunlight
            or EnvironmentChannel.Moonlight
            or EnvironmentChannel.MoonColor
            or EnvironmentChannel.CloudPrimaryColor
            or EnvironmentChannel.CloudSecondaryColor
            or EnvironmentChannel.RainColor
            or EnvironmentChannel.ParticleColor
            or EnvironmentChannel.GradeTint => CueValueKind.Colour,
        EnvironmentChannel.SkyTexture
            or EnvironmentChannel.Weather
            or EnvironmentChannel.CloudTexture
            or EnvironmentChannel.CloudSideTexture
            or EnvironmentChannel.ParticleTexture => CueValueKind.Choice,
        _ => CueValueKind.Number,
    };

    public static bool HasNoAlpha(EnvironmentChannel channel) => channel
        is EnvironmentChannel.AmbientColor
        or EnvironmentChannel.Sunlight
        or EnvironmentChannel.Moonlight
        or EnvironmentChannel.CloudPrimaryColor
        or EnvironmentChannel.CloudSecondaryColor
        or EnvironmentChannel.GradeTint;

    public static bool IsTimeOrWeather(EnvironmentChannel channel) => channel is EnvironmentChannel.DayTime or EnvironmentChannel.Weather;

    // The part of a look a channel belongs to, so the channels a look already sets can be told.
    public static LookParts PartOf(EnvironmentChannel channel) => channel switch
    {
        >= EnvironmentChannel.FogColor and <= EnvironmentChannel.FogOpacity => LookParts.Fog,
        EnvironmentChannel.AmbientColor or EnvironmentChannel.AmbientSaturation => LookParts.Ambient,
        EnvironmentChannel.SkyTexture => LookParts.Sky,
        EnvironmentChannel.DayTime => LookParts.Time,
        EnvironmentChannel.Weather => LookParts.Weather,
        EnvironmentChannel.Sunlight or EnvironmentChannel.Moonlight => LookParts.Sun,
        >= EnvironmentChannel.ConstellationIntensity and <= EnvironmentChannel.MoonBrightness => LookParts.Stars,
        >= EnvironmentChannel.CloudPrimaryColor and <= EnvironmentChannel.CloudSideTexture => LookParts.Clouds,
        >= EnvironmentChannel.Raindrops and <= EnvironmentChannel.RainColor => LookParts.Rain,
        >= EnvironmentChannel.ParticleIntensity and <= EnvironmentChannel.ParticleTexture => LookParts.Particles,
        >= EnvironmentChannel.WindDirection and <= EnvironmentChannel.WindSpeed => LookParts.Wind,
        >= EnvironmentChannel.GradeHue and <= EnvironmentChannel.GradeGain => LookParts.Grade,
        _ => LookParts.None,
    };

    public static IReadOnlyList<EnvironmentChannel> SetBy(EnvironmentOverride look)
    {
        var parts = StagedLook.PartsOf(look);
        return [.. All.Where(channel => (parts & PartOf(channel)) != LookParts.None)];
    }

    // Nothing is read for a sky or weather the tableau does not set: the game's own then stands.
    public static CueValue? Read(EnvironmentOverride look, RealEnvironment real, EnvironmentChannel channel)
    {
        var fog = look.Fog ?? real.Look.Fog;
        var ambient = look.Ambient ?? real.Look.Ambient;
        var sun = look.Sun ?? real.Look.Sun;
        var stars = look.Stars ?? real.Look.Stars;
        var clouds = look.Clouds ?? real.Look.Clouds;
        var rain = look.Rain ?? real.Look.Rain;
        var particles = look.Particles ?? real.Look.Particles;
        var wind = look.Wind ?? real.Look.Wind;
        var grade = look.Grade ?? real.Look.Grade;

        return channel switch
        {
            EnvironmentChannel.FogColor => CueValue.Colour(fog.Color),
            EnvironmentChannel.FogDistance => CueValue.Number(fog.Distance),
            EnvironmentChannel.FogThickness => CueValue.Number(fog.Thickness),
            EnvironmentChannel.FogOpacity => CueValue.Number(fog.Opacity),
            EnvironmentChannel.AmbientColor => CueValue.Colour(ambient.Color),
            EnvironmentChannel.AmbientSaturation => CueValue.Number(ambient.Saturation),
            EnvironmentChannel.SkyTexture => look.SkyTextureId is { } sky ? CueValue.Chosen(sky) : null,
            EnvironmentChannel.DayTime => CueValue.Number(look.DayTimeSeconds ?? real.DayTimeSeconds),
            EnvironmentChannel.Weather => look.WeatherId is { } weather ? CueValue.Chosen(weather) : null,
            EnvironmentChannel.Sunlight => CueValue.Colour(sun.SunlightColor),
            EnvironmentChannel.Moonlight => CueValue.Colour(sun.MoonlightColor),
            EnvironmentChannel.ConstellationIntensity => CueValue.Number(stars.ConstellationIntensity),
            EnvironmentChannel.ConstellationCount => CueValue.Number(stars.ConstellationCount),
            EnvironmentChannel.StarCount => CueValue.Number(stars.StarCount),
            EnvironmentChannel.GalaxyIntensity => CueValue.Number(stars.GalaxyIntensity),
            EnvironmentChannel.StarIntensity => CueValue.Number(stars.StarIntensity),
            EnvironmentChannel.MoonColor => CueValue.Colour(stars.MoonColor),
            EnvironmentChannel.MoonBrightness => CueValue.Number(stars.MoonBrightness),
            EnvironmentChannel.CloudPrimaryColor => CueValue.Colour(clouds.PrimaryColor),
            EnvironmentChannel.CloudSecondaryColor => CueValue.Colour(clouds.SecondaryColor),
            EnvironmentChannel.CloudShadowStop => CueValue.Number(clouds.ShadowStop),
            EnvironmentChannel.CloudHeight => CueValue.Number(clouds.Height),
            EnvironmentChannel.CloudTexture => CueValue.Chosen(clouds.TextureId),
            EnvironmentChannel.CloudSideTexture => CueValue.Chosen(clouds.SideTextureId),
            EnvironmentChannel.Raindrops => CueValue.Number(rain.Raindrops),
            EnvironmentChannel.RainIntensity => CueValue.Number(rain.Intensity),
            EnvironmentChannel.RainWeight => CueValue.Number(rain.Weight),
            EnvironmentChannel.RainScatter => CueValue.Number(rain.Scatter),
            EnvironmentChannel.RainSize => CueValue.Number(rain.Size),
            EnvironmentChannel.RainColor => CueValue.Colour(rain.Color),
            EnvironmentChannel.ParticleIntensity => CueValue.Number(particles.Intensity),
            EnvironmentChannel.ParticleWeight => CueValue.Number(particles.Weight),
            EnvironmentChannel.ParticleSpread => CueValue.Number(particles.Spread),
            EnvironmentChannel.ParticleSpeed => CueValue.Number(particles.Speed),
            EnvironmentChannel.ParticleSize => CueValue.Number(particles.Size),
            EnvironmentChannel.ParticleColor => CueValue.Colour(particles.Color),
            EnvironmentChannel.ParticleGlow => CueValue.Number(particles.Glow),
            EnvironmentChannel.ParticleSpin => CueValue.Number(particles.Spin),
            EnvironmentChannel.ParticleTexture => CueValue.Chosen(particles.TextureId),
            EnvironmentChannel.WindDirection => CueValue.Number(wind.Direction),
            EnvironmentChannel.WindAngle => CueValue.Number(wind.Angle),
            EnvironmentChannel.WindSpeed => CueValue.Number(wind.Speed),
            EnvironmentChannel.GradeHue => CueValue.Number(grade.Hue),
            EnvironmentChannel.GradeSaturation => CueValue.Number(grade.Saturation),
            EnvironmentChannel.GradeBrightness => CueValue.Number(grade.Brightness),
            EnvironmentChannel.GradeContrast => CueValue.Number(grade.Contrast),
            EnvironmentChannel.GradeTint => CueValue.Colour(grade.TintColor),
            EnvironmentChannel.GradeTintStrength => CueValue.Number(grade.TintStrength),
            EnvironmentChannel.GradeSepia => CueValue.Number(grade.Sepia),
            EnvironmentChannel.GradeMonochrome => CueValue.Number(grade.Monochrome),
            EnvironmentChannel.GradeCrush => CueValue.Number(grade.Crush),
            EnvironmentChannel.GradeGain => CueValue.Number(grade.Gain),
            _ => null,
        };
    }

    // A group the tableau leaves alone is filled from the game's own before the one channel is set in it.
    public static EnvironmentOverride Write(EnvironmentOverride look, RealEnvironment real, EnvironmentChannel channel, CueValue value)
    {
        var fog = look.Fog ?? real.Look.Fog;
        var ambient = look.Ambient ?? real.Look.Ambient;
        var sun = look.Sun ?? real.Look.Sun;
        var stars = look.Stars ?? real.Look.Stars;
        var clouds = look.Clouds ?? real.Look.Clouds;
        var rain = look.Rain ?? real.Look.Rain;
        var particles = look.Particles ?? real.Look.Particles;
        var wind = look.Wind ?? real.Look.Wind;
        var grade = look.Grade ?? real.Look.Grade;
        var number = value.AsNumber;
        var colour = value.Amount;
        var opaque = value.AsOpaqueColour;

        return channel switch
        {
            EnvironmentChannel.FogColor => look with { Fog = fog with { Color = colour } },
            EnvironmentChannel.FogDistance => look with { Fog = fog with { Distance = number } },
            EnvironmentChannel.FogThickness => look with { Fog = fog with { Thickness = number } },
            EnvironmentChannel.FogOpacity => look with { Fog = fog with { Opacity = number } },
            EnvironmentChannel.AmbientColor => look with { Ambient = ambient with { Color = opaque } },
            EnvironmentChannel.AmbientSaturation => look with { Ambient = ambient with { Saturation = number } },
            EnvironmentChannel.SkyTexture => look with { SkyTextureId = value.Choice },
            EnvironmentChannel.DayTime => look with { DayTimeSeconds = TimeOfDay.Wrap(number) },
            EnvironmentChannel.Weather => look with { WeatherId = (byte)Math.Min(value.Choice, byte.MaxValue) },
            EnvironmentChannel.Sunlight => look with { Sun = sun with { SunlightColor = opaque } },
            EnvironmentChannel.Moonlight => look with { Sun = sun with { MoonlightColor = opaque } },
            EnvironmentChannel.ConstellationIntensity => look with { Stars = stars with { ConstellationIntensity = number } },
            EnvironmentChannel.ConstellationCount => look with { Stars = stars with { ConstellationCount = number } },
            EnvironmentChannel.StarCount => look with { Stars = stars with { StarCount = number } },
            EnvironmentChannel.GalaxyIntensity => look with { Stars = stars with { GalaxyIntensity = number } },
            EnvironmentChannel.StarIntensity => look with { Stars = stars with { StarIntensity = number } },
            EnvironmentChannel.MoonColor => look with { Stars = stars with { MoonColor = colour } },
            EnvironmentChannel.MoonBrightness => look with { Stars = stars with { MoonBrightness = number } },
            EnvironmentChannel.CloudPrimaryColor => look with { Clouds = clouds with { PrimaryColor = opaque } },
            EnvironmentChannel.CloudSecondaryColor => look with { Clouds = clouds with { SecondaryColor = opaque } },
            EnvironmentChannel.CloudShadowStop => look with { Clouds = clouds with { ShadowStop = number } },
            EnvironmentChannel.CloudHeight => look with { Clouds = clouds with { Height = number } },
            EnvironmentChannel.CloudTexture => look with { Clouds = clouds with { TextureId = value.Choice } },
            EnvironmentChannel.CloudSideTexture => look with { Clouds = clouds with { SideTextureId = value.Choice } },
            EnvironmentChannel.Raindrops => look with { Rain = rain with { Raindrops = number } },
            EnvironmentChannel.RainIntensity => look with { Rain = rain with { Intensity = number } },
            EnvironmentChannel.RainWeight => look with { Rain = rain with { Weight = number } },
            EnvironmentChannel.RainScatter => look with { Rain = rain with { Scatter = number } },
            EnvironmentChannel.RainSize => look with { Rain = rain with { Size = number } },
            EnvironmentChannel.RainColor => look with { Rain = rain with { Color = colour } },
            EnvironmentChannel.ParticleIntensity => look with { Particles = particles with { Intensity = number } },
            EnvironmentChannel.ParticleWeight => look with { Particles = particles with { Weight = number } },
            EnvironmentChannel.ParticleSpread => look with { Particles = particles with { Spread = number } },
            EnvironmentChannel.ParticleSpeed => look with { Particles = particles with { Speed = number } },
            EnvironmentChannel.ParticleSize => look with { Particles = particles with { Size = number } },
            EnvironmentChannel.ParticleColor => look with { Particles = particles with { Color = colour } },
            EnvironmentChannel.ParticleGlow => look with { Particles = particles with { Glow = number } },
            EnvironmentChannel.ParticleSpin => look with { Particles = particles with { Spin = number } },
            EnvironmentChannel.ParticleTexture => look with { Particles = particles with { TextureId = value.Choice } },
            EnvironmentChannel.WindDirection => look with { Wind = wind with { Direction = number } },
            EnvironmentChannel.WindAngle => look with { Wind = wind with { Angle = number } },
            EnvironmentChannel.WindSpeed => look with { Wind = wind with { Speed = number } },
            EnvironmentChannel.GradeHue => look with { Grade = grade with { Hue = number } },
            EnvironmentChannel.GradeSaturation => look with { Grade = grade with { Saturation = number } },
            EnvironmentChannel.GradeBrightness => look with { Grade = grade with { Brightness = number } },
            EnvironmentChannel.GradeContrast => look with { Grade = grade with { Contrast = number } },
            EnvironmentChannel.GradeTint => look with { Grade = grade with { TintColor = opaque } },
            EnvironmentChannel.GradeTintStrength => look with { Grade = grade with { TintStrength = number } },
            EnvironmentChannel.GradeSepia => look with { Grade = grade with { Sepia = number } },
            EnvironmentChannel.GradeMonochrome => look with { Grade = grade with { Monochrome = number } },
            EnvironmentChannel.GradeCrush => look with { Grade = grade with { Crush = number } },
            EnvironmentChannel.GradeGain => look with { Grade = grade with { Gain = number } },
            _ => look,
        };
    }
}
