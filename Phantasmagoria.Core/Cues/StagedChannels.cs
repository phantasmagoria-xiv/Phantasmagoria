using Phantasmagoria.Core.Environment;

namespace Phantasmagoria.Core.Cues;

// One channel set in a look that is already staged, which then counts the channel's part as spoken for.
public static class StagedChannels
{
    public static StagedLook Write(StagedLook staged, EnvironmentChannel channel, CueValue value)
    {
        var look = staged.Look;
        var number = value.AsNumber;
        var colour = value.Amount;
        var opaque = value.AsOpaqueColour;

        return channel switch
        {
            EnvironmentChannel.FogColor => Fog(look.Fog with { Color = colour }),
            EnvironmentChannel.FogDistance => Fog(look.Fog with { Distance = number }),
            EnvironmentChannel.FogThickness => Fog(look.Fog with { Thickness = number }),
            EnvironmentChannel.FogOpacity => Fog(look.Fog with { Opacity = number }),
            EnvironmentChannel.AmbientColor => Ambient(look.Ambient with { Color = opaque }),
            EnvironmentChannel.AmbientSaturation => Ambient(look.Ambient with { Saturation = number }),
            EnvironmentChannel.SkyTexture => staged with { Look = look with { SkyTextureId = value.Choice }, Spoken = staged.Spoken | LookParts.Sky },
            EnvironmentChannel.DayTime => staged with { DayTimeSeconds = TimeOfDay.Wrap(number), Spoken = staged.Spoken | LookParts.Time },
            EnvironmentChannel.Weather => staged with { Weather = (byte)Math.Min(value.Choice, byte.MaxValue), Spoken = staged.Spoken | LookParts.Weather },
            EnvironmentChannel.Sunlight => Sun(look.Sun with { SunlightColor = opaque }),
            EnvironmentChannel.Moonlight => Sun(look.Sun with { MoonlightColor = opaque }),
            EnvironmentChannel.ConstellationIntensity => Stars(look.Stars with { ConstellationIntensity = number }),
            EnvironmentChannel.ConstellationCount => Stars(look.Stars with { ConstellationCount = number }),
            EnvironmentChannel.StarCount => Stars(look.Stars with { StarCount = number }),
            EnvironmentChannel.GalaxyIntensity => Stars(look.Stars with { GalaxyIntensity = number }),
            EnvironmentChannel.StarIntensity => Stars(look.Stars with { StarIntensity = number }),
            EnvironmentChannel.MoonColor => Stars(look.Stars with { MoonColor = colour }),
            EnvironmentChannel.MoonBrightness => Stars(look.Stars with { MoonBrightness = number }),
            EnvironmentChannel.CloudPrimaryColor => Clouds(look.Clouds with { PrimaryColor = opaque }),
            EnvironmentChannel.CloudSecondaryColor => Clouds(look.Clouds with { SecondaryColor = opaque }),
            EnvironmentChannel.CloudShadowStop => Clouds(look.Clouds with { ShadowStop = number }),
            EnvironmentChannel.CloudHeight => Clouds(look.Clouds with { Height = number }),
            EnvironmentChannel.CloudTexture => Clouds(look.Clouds with { TextureId = value.Choice }),
            EnvironmentChannel.CloudSideTexture => Clouds(look.Clouds with { SideTextureId = value.Choice }),
            EnvironmentChannel.Raindrops => Rain(look.Rain with { Raindrops = number }),
            EnvironmentChannel.RainIntensity => Rain(look.Rain with { Intensity = number }),
            EnvironmentChannel.RainWeight => Rain(look.Rain with { Weight = number }),
            EnvironmentChannel.RainScatter => Rain(look.Rain with { Scatter = number }),
            EnvironmentChannel.RainSize => Rain(look.Rain with { Size = number }),
            EnvironmentChannel.RainColor => Rain(look.Rain with { Color = colour }),
            EnvironmentChannel.ParticleIntensity => Particles(look.Particles with { Intensity = number }),
            EnvironmentChannel.ParticleWeight => Particles(look.Particles with { Weight = number }),
            EnvironmentChannel.ParticleSpread => Particles(look.Particles with { Spread = number }),
            EnvironmentChannel.ParticleSpeed => Particles(look.Particles with { Speed = number }),
            EnvironmentChannel.ParticleSize => Particles(look.Particles with { Size = number }),
            EnvironmentChannel.ParticleColor => Particles(look.Particles with { Color = colour }),
            EnvironmentChannel.ParticleGlow => Particles(look.Particles with { Glow = number }),
            EnvironmentChannel.ParticleSpin => Particles(look.Particles with { Spin = number }),
            EnvironmentChannel.ParticleTexture => Particles(look.Particles with { TextureId = value.Choice }),
            EnvironmentChannel.WindDirection => Wind(look.Wind with { Direction = number }),
            EnvironmentChannel.WindAngle => Wind(look.Wind with { Angle = number }),
            EnvironmentChannel.WindSpeed => Wind(look.Wind with { Speed = number }),
            EnvironmentChannel.GradeHue => Grade(look.Grade with { Hue = number }),
            EnvironmentChannel.GradeSaturation => Grade(look.Grade with { Saturation = number }),
            EnvironmentChannel.GradeBrightness => Grade(look.Grade with { Brightness = number }),
            EnvironmentChannel.GradeContrast => Grade(look.Grade with { Contrast = number }),
            EnvironmentChannel.GradeTint => Grade(look.Grade with { TintColor = opaque }),
            EnvironmentChannel.GradeTintStrength => Grade(look.Grade with { TintStrength = number }),
            EnvironmentChannel.GradeSepia => Grade(look.Grade with { Sepia = number }),
            EnvironmentChannel.GradeMonochrome => Grade(look.Grade with { Monochrome = number }),
            EnvironmentChannel.GradeCrush => Grade(look.Grade with { Crush = number }),
            EnvironmentChannel.GradeGain => Grade(look.Grade with { Gain = number }),
            _ => staged,
        };

        StagedLook Fog(FogLook fog) => staged with { Look = look with { Fog = fog }, Spoken = staged.Spoken | LookParts.Fog };
        StagedLook Ambient(AmbientLook ambient) => staged with { Look = look with { Ambient = ambient }, Spoken = staged.Spoken | LookParts.Ambient };
        StagedLook Sun(SunLook sun) => staged with { Look = look with { Sun = sun }, Spoken = staged.Spoken | LookParts.Sun };
        StagedLook Stars(StarLook stars) => staged with { Look = look with { Stars = stars }, Spoken = staged.Spoken | LookParts.Stars };
        StagedLook Clouds(CloudLook clouds) => staged with { Look = look with { Clouds = clouds }, Spoken = staged.Spoken | LookParts.Clouds };
        StagedLook Rain(RainLook rain) => staged with { Look = look with { Rain = rain }, Spoken = staged.Spoken | LookParts.Rain };
        StagedLook Particles(ParticleLook particles) => staged with { Look = look with { Particles = particles }, Spoken = staged.Spoken | LookParts.Particles };
        StagedLook Wind(WindLook wind) => staged with { Look = look with { Wind = wind }, Spoken = staged.Spoken | LookParts.Wind };
        StagedLook Grade(GradeLook grade) => staged with { Look = look with { Grade = grade }, Spoken = staged.Spoken | LookParts.Grade };
    }
}
