using System.Numerics;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Environment.Borrowed;

namespace Phantasmagoria.Core.Studio;

public enum LookLayer
{
    Sky,
    Light,
    Fog,
    Clouds,
    Rain,
    SnowAndDust,
    Wind,
    Effects,
    Grade,
}

// What a weather is made of, in the pieces a host would name, each over one or more of the desk's groups.
public static class LookLayers
{
    private const float Close = 1e-3f;

    public static IReadOnlyList<LookLayer> All { get; } = Enum.GetValues<LookLayer>();

    public static string NameOf(LookLayer layer) => layer switch
    {
        LookLayer.Sky => "Sky",
        LookLayer.Light => "Light",
        LookLayer.Fog => "Fog",
        LookLayer.Clouds => "Clouds",
        LookLayer.Rain => "Rain",
        LookLayer.SnowAndDust => "Snow and dust",
        LookLayer.Wind => "Wind",
        LookLayer.Effects => "Weather effects",
        _ => "Colour grade",
    };

    public static IReadOnlyList<LookGroup> GroupsOf(LookLayer layer) => layer switch
    {
        LookLayer.Sky => [LookGroup.Sky, LookGroup.Stars],
        LookLayer.Light => [LookGroup.Sun, LookGroup.Ambient],
        LookLayer.Fog => [LookGroup.Fog],
        LookLayer.Clouds => [LookGroup.Clouds],
        LookLayer.Rain => [LookGroup.Rain],
        LookLayer.SnowAndDust => [LookGroup.Particles],
        LookLayer.Wind => [LookGroup.Wind],
        LookLayer.Effects => [LookGroup.Effects],
        _ => [LookGroup.Grade],
    };

    public static bool Has(EnvironmentOverride look, LookLayer layer) => layer switch
    {
        LookLayer.Sky => look.SkyTextureId is not null || look.Stars is not null,
        LookLayer.Light => look.Sun is not null || look.Ambient is not null,
        LookLayer.Fog => look.Fog is not null,
        LookLayer.Clouds => look.Clouds is not null,
        LookLayer.Rain => look.Rain is not null,
        LookLayer.SnowAndDust => look.Particles is not null,
        LookLayer.Wind => look.Wind is not null,
        LookLayer.Effects => look.WeatherEffects is not null,
        _ => look.Grade is not null,
    };

    // The look with one layer's channels taken from another. Whatever that other leaves to the game, it leaves too.
    // Ambient light is only taken when the other sets it, as a borrowed weather never does.
    public static EnvironmentOverride Take(EnvironmentOverride into, EnvironmentOverride from, LookLayer layer) => layer switch
    {
        LookLayer.Sky => into with { SkyTextureId = from.SkyTextureId, Stars = from.Stars },
        LookLayer.Light => into with { Sun = from.Sun, Ambient = from.Ambient ?? into.Ambient },
        LookLayer.Fog => into with { Fog = from.Fog },
        LookLayer.Clouds => into with { Clouds = from.Clouds },
        LookLayer.Rain => into with { Rain = from.Rain },
        LookLayer.SnowAndDust => into with { Particles = from.Particles },
        LookLayer.Wind => into with { Wind = from.Wind },
        LookLayer.Effects => into with { WeatherEffects = from.WeatherEffects },
        _ => into with { Grade = from.Grade },
    };

    // Whether two looks agree on a layer, near enough that a value sent and read back still counts. Light compares
    // sunlight and moonlight only: ambient light is never borrowed, so a host's own ambient does not make it theirs.
    public static bool Same(EnvironmentOverride one, EnvironmentOverride other, LookLayer layer) => layer switch
    {
        LookLayer.Sky => one.SkyTextureId == other.SkyTextureId && Near(one.Stars, other.Stars, Floats),
        LookLayer.Light => Near(one.Sun, other.Sun, Floats),
        LookLayer.Fog => Near(one.Fog, other.Fog, Floats),
        LookLayer.Clouds => Near(one.Clouds, other.Clouds, Floats),
        LookLayer.Rain => Near(one.Rain, other.Rain, Floats),
        LookLayer.SnowAndDust => Near(one.Particles, other.Particles, Floats),
        LookLayer.Wind => Near(one.Wind, other.Wind, Floats),
        LookLayer.Effects => one.WeatherEffects == other.WeatherEffects,
        _ => Near(one.Grade, other.Grade, Floats),
    };

    public static IReadOnlyList<LookLayer> Differing(EnvironmentOverride one, EnvironmentOverride other) =>
        [.. All.Where(layer => !Same(one, other, layer))];

    // One line saying what a layer is doing, for a host scanning the list.
    public static string Summary(EnvironmentOverride look, LookLayer layer) => layer switch
    {
        LookLayer.Sky => SkySummary(look.SkyTextureId, look.Stars),
        LookLayer.Light => look.Sun is { } sun ? LightSummary(sun, look.Ambient) : look.Ambient is not null ? "Your own ambient light" : "The game's own light",
        LookLayer.Fog => look.Fog is { } fog ? FogSummary(fog) : "The game's own fog",
        LookLayer.Clouds => look.Clouds is { } clouds ? $"{Capitalised(Tone(clouds.PrimaryColor))} clouds, pattern {clouds.TextureId}" : "The game's own clouds",
        LookLayer.Rain => look.Rain is { } rain ? RainSummary(rain) : "The game's own rain",
        LookLayer.SnowAndDust => look.Particles is { } particles ? ParticleSummary(particles) : "The game's own snow and dust",
        LookLayer.Wind => look.Wind is { } wind ? WindSummary(wind) : "The game's own wind",
        LookLayer.Effects => look.WeatherEffects is { } effects ? EffectsSummary(effects) : "The game's own weather effects",
        _ => look.Grade is { } grade ? GradeSummary(grade) : "No colour grade",
    };

    public static string EffectNameOf(WeatherEffectSlot slot) => WeatherEffects.NameOf(slot.Path) is { } name ? Capitalised(name) : slot.Name;

    // A word for a colour: its hue, or grey, white or dark when it has little colour or light.
    public static string Tone(Vector3 colour)
    {
        colour = Vector3.Max(colour, Vector3.Zero);
        var brightest = MathF.Max(colour.X, MathF.Max(colour.Y, colour.Z));
        if (brightest < 0.08f)
        {
            return "dark";
        }

        var even = colour / brightest;
        var dimmest = MathF.Min(even.X, MathF.Min(even.Y, even.Z));
        if (1f - dimmest < 0.15f)
        {
            return brightest >= 0.85f ? "white" : "grey";
        }

        var faint = 1f - dimmest < 0.35f;
        return HueOf(even, dimmest) switch
        {
            < 20f or >= 340f => faint ? "reddish" : "red",
            < 50f => "warm",
            < 70f => "golden",
            < 160f => faint ? "greenish" : "green",
            < 200f => "teal",
            < 255f => faint ? "bluish" : "blue",
            < 290f => "violet",
            _ => faint ? "pinkish" : "pink",
        };
    }

    private static string SkySummary(uint? sky, StarLook? stars)
    {
        var skyPart = sky is { } id ? $"Sky {id}" : "The game's own sky";
        return stars switch
        {
            null => skyPart,
            { StarCount: >= 3f } => $"{skyPart}, starry at night",
            { StarCount: >= 0.5f } => $"{skyPart}, a few stars at night",
            _ => $"{skyPart}, no stars",
        };
    }

    private static string LightSummary(SunLook sun, AmbientLook? ambient)
    {
        var moon = VisibilityFloor.LuminanceOf(sun.MoonlightColor) switch
        {
            <= 0.01f => "no moonlight",
            < 0.15f => "faint moonlight",
            _ => $"{Tone(sun.MoonlightColor)} moonlight",
        };
        var light = $"{Capitalised(Tone(sun.SunlightColor))} sunlight, {moon}";
        return ambient is null ? light : $"{light}, your own ambient";
    }

    private static string FogSummary(FogLook fog)
    {
        var tone = Tone(new Vector3(fog.Color.X, fog.Color.Y, fog.Color.Z));
        var how = fog.Opacity switch
        {
            < 0.1f => "Barely any fog",
            < 0.35f => $"Light {tone} haze",
            < 0.7f => $"{Capitalised(tone)} fog",
            _ => $"Thick {tone} fog",
        };
        return fog.Distance > 1f && fog.Opacity >= 0.1f ? $"{how} from {fog.Distance:0} yalms" : how;
    }

    private static string RainSummary(RainLook rain) =>
        rain.Raindrops <= 0f || rain.Intensity <= 0f ? "No rain"
        : rain.Intensity < 0.5f ? "Light rain"
        : rain.Intensity < 1.2f ? "Rain"
        : "Heavy rain";

    private static string ParticleSummary(ParticleLook particles)
    {
        if (particles.Intensity <= 0f)
        {
            return "No snow or dust";
        }

        var what = particles.TextureId switch
        {
            BorrowedLook.SnowTexture => "snow",
            BorrowedLook.FirstDustTexture => "petals",
            BorrowedLook.FirstDustTexture + 4 => "embers",
            >= BorrowedLook.FirstDustTexture and <= BorrowedLook.LastDustTexture => "dust",
            _ => "particles you can't see",
        };
        return particles.Intensity switch
        {
            < 0.4f => $"Light {what}",
            > 1.5f => $"Heavy {what}",
            _ => Capitalised(what),
        };
    }

    private static string WindSummary(WindLook wind) => wind.Speed switch
    {
        <= 0.1f => "Still air",
        < 2f => "A light breeze",
        < 6f => "Wind",
        _ => "Strong wind",
    };

    private static string EffectsSummary(WeatherEffectsLook effects)
    {
        List<string> parts = [];
        if (effects.Near is { } near)
        {
            parts.Add($"{EffectNameOf(near)} close by");
        }

        if (effects.Far is { } far)
        {
            parts.Add($"{EffectNameOf(far)} far off");
        }

        if (effects.FlashRate > 0f)
        {
            parts.Add("lightning flashes");
        }

        return parts.Count == 0 ? "No weather effects" : Capitalised(string.Join(", ", parts.Select((part, index) => index == 0 ? part : part.ToLowerInvariant())));
    }

    private static string GradeSummary(GradeLook grade)
    {
        if (grade.IsNeutral)
        {
            return "No colour grade";
        }

        if (GradePresets.All.FirstOrDefault(preset => Near(preset.Grade, grade, Floats)) is { } preset)
        {
            return preset.Name;
        }

        return grade switch
        {
            { Monochrome: >= 0.5f } => "Black and white",
            { Sepia: >= 0.5f } => "Sepia",
            { TintStrength: >= 0.1f } => $"Washed {Tone(grade.TintColor)}",
            { Saturation: <= -0.3f } => "Muted colour",
            { Saturation: >= 0.3f } => "Vivid colour",
            _ => "A gentle grade",
        };
    }

    private static float HueOf(Vector3 even, float dimmest)
    {
        var spread = 1f - dimmest;
        var hue = even.X >= 1f ? (even.Y - even.Z) / spread
            : even.Y >= 1f ? 2f + (even.Z - even.X) / spread
            : 4f + (even.X - even.Y) / spread;
        return (hue * 60f + 360f) % 360f;
    }

    private static string Capitalised(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static bool Near<T>(T? one, T? other, Func<T, IEnumerable<float>> floats)
        where T : struct
    {
        if (one is null || other is null)
        {
            return one is null && other is null;
        }

        return floats(one.Value).Zip(floats(other.Value)).All(pair => MathF.Abs(pair.First - pair.Second) <= Close * MathF.Max(1f, MathF.Abs(pair.First)));
    }

    private static bool Near<T>(T one, T other, Func<T, IEnumerable<float>> floats)
        where T : struct => Near<T>((T?)one, (T?)other, floats);

    private static IEnumerable<float> Floats(StarLook stars) =>
        [stars.ConstellationIntensity, stars.ConstellationCount, stars.StarCount, stars.GalaxyIntensity, stars.StarIntensity, .. Floats(stars.MoonColor), stars.MoonBrightness];

    private static IEnumerable<float> Floats(SunLook sun) => [.. Floats(sun.SunlightColor), .. Floats(sun.MoonlightColor)];

    private static IEnumerable<float> Floats(FogLook fog) => [.. Floats(fog.Color), fog.Distance, fog.Thickness, fog.Opacity];

    private static IEnumerable<float> Floats(CloudLook clouds) =>
        [.. Floats(clouds.PrimaryColor), .. Floats(clouds.SecondaryColor), clouds.ShadowStop, clouds.Height, clouds.TextureId, clouds.SideTextureId];

    private static IEnumerable<float> Floats(RainLook rain) => [rain.Raindrops, rain.Intensity, rain.Weight, rain.Scatter, rain.Size, .. Floats(rain.Color)];

    private static IEnumerable<float> Floats(ParticleLook particles) =>
        [particles.Intensity, particles.Weight, particles.Spread, particles.Speed, particles.Size, .. Floats(particles.Color), particles.Glow, particles.Spin, particles.TextureId];

    private static IEnumerable<float> Floats(WindLook wind) => [wind.Direction, wind.Angle, wind.Speed];

    private static IEnumerable<float> Floats(GradeLook grade) =>
        [grade.Hue, grade.Saturation, grade.Brightness, grade.Contrast, .. Floats(grade.TintColor), grade.TintStrength, grade.Sepia, grade.Monochrome, grade.Crush, grade.Gain];

    private static IEnumerable<float> Floats(Vector3 colour) => [colour.X, colour.Y, colour.Z];

    private static IEnumerable<float> Floats(Vector4 colour) => [colour.X, colour.Y, colour.Z, colour.W];
}
