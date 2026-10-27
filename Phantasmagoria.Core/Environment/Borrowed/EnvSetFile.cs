using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Phantasmagoria.Core.Environment.Borrowed;

// A colour as the game's environment files keep it: four bytes and a separate intensity.
public readonly record struct EnvColour(Vector3 Rgb, float Alpha, float Intensity)
{
    public Vector3 Lit => Rgb * Intensity;
}

public readonly record struct LightingKey(float Time, EnvColour Sunlight, EnvColour Moonlight);

public readonly record struct CloudKey(float Time, uint Texture, uint SideTexture, float Height, float ShadowStop, EnvColour Primary, EnvColour Secondary);

// Rain, snow and dust share one shape. Sprite is a dust key's choice among the dust textures.
public readonly record struct ParticleKey(
    float Time,
    float First,
    float Second,
    float Third,
    float Fourth,
    float Fifth,
    float Sixth,
    float Seventh,
    EnvColour Colour,
    uint Sprite);

public readonly record struct WindKey(float Time, float AzimuthDegrees, float Angle, float Strength);

public readonly record struct FilterKey(
    float Time,
    float Hue,
    float Saturation,
    float Brightness,
    float Contrast,
    EnvColour Tint,
    float TintStrength,
    float Sepia,
    float Monochrome,
    float Negative,
    float BlackPoint,
    float WhitePoint);

public readonly record struct StarKey(
    float Time,
    float ConstellationIntensity,
    float ConstellationCount,
    float StarCount,
    float GalaxyIntensity,
    float MoonBrightness,
    float StarIntensity,
    EnvColour Moon);

public readonly record struct FogKey(float Time, EnvColour Colour, float Distance, float Thickness, float Opacity);

// One of an effect key's two places: an effect file (empty for none), the tint the game gives it and its size.
public readonly record struct EffectSlot(string Path, EnvColour Tint, float Scale);

// A key of a weather's effect timeline as the game reads it: the effect left at the zone's origin and the one kept on
// the camera, how many seconds a change of file fades over, which of the camera's two sky tests (1 or 2, 0 for none)
// the camera's effect fades by, and the sky's lightning flashes, a colour and how often.
public readonly record struct EffectKey(float Time, EffectSlot Far, EffectSlot Near, float FadeSeconds, uint Cover, EnvColour Flash, float FlashRate);

// One weather's section of an environment file: its timelines over the day, each in order of time, and the effect
// files its effect timeline plays, in the order they first appear.
public sealed record EnvWeather(
    uint WeatherId,
    uint SkyTextureId,
    IReadOnlyList<LightingKey> Lighting,
    IReadOnlyList<CloudKey> Clouds,
    IReadOnlyList<ParticleKey> Rain,
    IReadOnlyList<ParticleKey> Snow,
    IReadOnlyList<ParticleKey> Dust,
    IReadOnlyList<WindKey> Wind,
    IReadOnlyList<FilterKey> Filter,
    IReadOnlyList<StarKey> Stars,
    IReadOnlyList<FogKey> Fog,
    IReadOnlyList<string> Effects)
{
    public IReadOnlyList<EffectKey> EffectKeys { get; init; } = [];
}

// Reads a zone's environment file (.envb): an ENVS block of sections, one per weather, each a list of timelines by
// kind, each a table of keyframe offsets. Every keyframe begins with its time of day in seconds and keeps its colours
// at offsets from its own start. Only version 6 with the Dawntrail marker is read, which is every file the game ships
// (549 of 549 at patch 7.5). Anything else, or anything out of bounds, gives no sections at all rather than a guess.
public static class EnvSetFile
{
    public const uint ReadVersion = 6;

    private const int EnvsAt = 0x0C;
    private const int SectionSize = 0x10;
    private const int TimelineSize = 0x0C;
    private const int MostSections = 64;
    private const int MostKeys = 256;
    private const int MostEffectsAKey = 8;
    private const int LongestPath = 256;
    private const uint DawntrailMarker = 0x56373030;

    private enum Kind
    {
        Lighting = 0,
        Cloud = 2,
        Rain = 3,
        Snow = 4,
        Dust = 5,
        Wind = 6,
        ColorFilter = 10,
        Effect = 11,
        Starfield = 12,
        VerticalFog = 13,
    }

    public static IReadOnlyList<EnvWeather> Read(ReadOnlySpan<byte> file)
    {
        try
        {
            return ReadOrThrow(file);
        }
        catch (FormatException)
        {
            return [];
        }
    }

    private static IReadOnlyList<EnvWeather> ReadOrThrow(ReadOnlySpan<byte> file)
    {
        if (file.Length < EnvsAt + 0x18 || !file.StartsWith("ENVB"u8) || !file[EnvsAt..].StartsWith("ENVS"u8))
        {
            throw new FormatException();
        }

        if (Unsigned(file, EnvsAt + 0x08) != ReadVersion)
        {
            throw new FormatException();
        }

        var first = EnvsAt + 0x08 + Signed(file, EnvsAt + 0x0C);
        var count = Signed(file, EnvsAt + 0x10);
        if (count is < 0 or > MostSections)
        {
            throw new FormatException();
        }

        var weathers = new List<EnvWeather>(count);
        for (var index = 0; index < count; index++)
        {
            weathers.Add(Section(file, first + (index * SectionSize)));
        }

        return weathers;
    }

    private static EnvWeather Section(ReadOnlySpan<byte> file, int at)
    {
        var timelines = at + Signed(file, at);
        var timelineCount = Signed(file, at + 0x04);
        var weather = Unsigned(file, at + 0x08);
        var footer = at + Signed(file, at + 0x0C);
        var sky = Unsigned(file, footer + 0x04);
        if (timelineCount is < 0 or > MostKeys)
        {
            throw new FormatException();
        }

        var lighting = new List<LightingKey>();
        var clouds = new List<CloudKey>();
        var rain = new List<ParticleKey>();
        var snow = new List<ParticleKey>();
        var dust = new List<ParticleKey>();
        var wind = new List<WindKey>();
        var filter = new List<FilterKey>();
        var stars = new List<StarKey>();
        var fog = new List<FogKey>();
        var effects = new List<(float Time, string Path)>();
        var effectKeys = new List<EffectKey>();

        for (var index = 0; index < timelineCount; index++)
        {
            var timeline = timelines + (index * TimelineSize);
            var table = timeline + Signed(file, timeline);
            var keys = Signed(file, timeline + 0x04);
            var kind = (Kind)Unsigned(file, timeline + 0x08);
            if (keys is < 0 or > MostKeys)
            {
                throw new FormatException();
            }

            for (var key = 0; key < keys; key++)
            {
                var start = table + Signed(file, table + (key * sizeof(int)));
                switch (kind)
                {
                    case Kind.Lighting:
                        lighting.Add(Lighting(file, start));
                        break;
                    case Kind.Cloud:
                        clouds.Add(Cloud(file, start));
                        break;
                    case Kind.Rain:
                        rain.Add(Particles(file, start));
                        break;
                    case Kind.Snow:
                        snow.Add(Particles(file, start));
                        break;
                    case Kind.Dust:
                        dust.Add(Particles(file, start));
                        break;
                    case Kind.Wind:
                        wind.Add(Wind(file, start));
                        break;
                    case Kind.ColorFilter:
                        filter.Add(Filter(file, start));
                        break;
                    case Kind.Starfield:
                        stars.Add(Stars(file, start));
                        break;
                    case Kind.VerticalFog:
                        fog.Add(Fog(file, start));
                        break;
                    case Kind.Effect:
                        var paths = Effects(file, start);
                        var effectKey = EffectKeyAt(file, start, paths);
                        effects.AddRange(paths.Where(path => path.Length > 0).Select(path => (effectKey.Time, path)));
                        effectKeys.Add(effectKey);
                        break;
                }
            }
        }

        return new EnvWeather(
            weather,
            sky,
            InTimeOrder(lighting, key => key.Time),
            InTimeOrder(clouds, key => key.Time),
            InTimeOrder(rain, key => key.Time),
            InTimeOrder(snow, key => key.Time),
            InTimeOrder(dust, key => key.Time),
            InTimeOrder(wind, key => key.Time),
            InTimeOrder(filter, key => key.Time),
            InTimeOrder(stars, key => key.Time),
            InTimeOrder(fog, key => key.Time),
            [.. effects.OrderBy(effect => effect.Time).Select(effect => effect.Path).Distinct(StringComparer.OrdinalIgnoreCase)])
        {
            EffectKeys = InTimeOrder(effectKeys, key => key.Time),
        };
    }

    private static LightingKey Lighting(ReadOnlySpan<byte> file, int at)
    {
        Marked(file, at + 0x2C);
        return new LightingKey(Time(file, at), ColourAt(file, at, 0x04), ColourAt(file, at, 0x18));
    }

    private static CloudKey Cloud(ReadOnlySpan<byte> file, int at) => new(
        Time(file, at),
        Unsigned(file, at + 0x04),
        Unsigned(file, at + 0x08),
        Number(file, at + 0x0C),
        Number(file, at + 0x10),
        ColourAt(file, at, 0x14),
        ColourAt(file, at, 0x18));

    private static ParticleKey Particles(ReadOnlySpan<byte> file, int at) => new(
        Time(file, at),
        Number(file, at + 0x04),
        Number(file, at + 0x08),
        Number(file, at + 0x0C),
        Number(file, at + 0x10),
        Number(file, at + 0x14),
        Number(file, at + 0x18),
        Number(file, at + 0x1C),
        ColourAt(file, at, 0x20),
        Unsigned(file, at + 0x24));

    private static WindKey Wind(ReadOnlySpan<byte> file, int at)
    {
        Marked(file, at + 0x10);
        return new WindKey(Time(file, at), Number(file, at + 0x04), Number(file, at + 0x08), Number(file, at + 0x0C));
    }

    private static FilterKey Filter(ReadOnlySpan<byte> file, int at)
    {
        Marked(file, at + 0x34);
        return new FilterKey(
            Time(file, at),
            Number(file, at + 0x04),
            Number(file, at + 0x08),
            Number(file, at + 0x0C),
            Number(file, at + 0x10),
            ColourAt(file, at, 0x14),
            Number(file, at + 0x18),
            Number(file, at + 0x1C),
            Number(file, at + 0x20),
            Number(file, at + 0x24),
            Number(file, at + 0x28),
            Number(file, at + 0x2C));
    }

    private static StarKey Stars(ReadOnlySpan<byte> file, int at) => new(
        Time(file, at),
        Number(file, at + 0x04),
        Number(file, at + 0x08),
        Number(file, at + 0x0C),
        Number(file, at + 0x10),
        Number(file, at + 0x18),
        Number(file, at + 0x1C),
        ColourAt(file, at, 0x14));

    private static FogKey Fog(ReadOnlySpan<byte> file, int at)
    {
        Marked(file, at + 0x20);
        return new FogKey(Time(file, at), ColourAt(file, at, 0x04), Number(file, at + 0x08), Number(file, at + 0x0C), Number(file, at + 0x18));
    }

    // A table of paths, each an offset from the table's start. An empty slot points at an empty string.
    private static List<string> Effects(ReadOnlySpan<byte> file, int at)
    {
        var table = at + Signed(file, at + 0x04);
        var count = Signed(file, at + 0x08);
        if (count is < 0 or > MostEffectsAKey)
        {
            throw new FormatException();
        }

        var paths = new List<string>(count);
        for (var slot = 0; slot < count; slot++)
        {
            paths.Add(PathAt(file, table + Signed(file, table + (slot * sizeof(int)))));
        }

        return paths;
    }

    // The game keeps the first two slots (ffxiv_dx11 0x140082470, which reads the rest of the key the same way).
    private static EffectKey EffectKeyAt(ReadOnlySpan<byte> file, int at, List<string> paths) => new(
        Time(file, at),
        new EffectSlot(paths.ElementAtOrDefault(0) ?? string.Empty, ColourAt(file, at, 0x0C), Number(file, at + 0x28)),
        new EffectSlot(paths.ElementAtOrDefault(1) ?? string.Empty, ColourAt(file, at, 0x10), Number(file, at + 0x2C)),
        Number(file, at + 0x18),
        Unsigned(file, at + 0x14),
        ColourAt(file, at, 0x20),
        Number(file, at + 0x24));

    private static string PathAt(ReadOnlySpan<byte> file, int at)
    {
        Within(file, at, 1);
        var end = file[at..].IndexOf((byte)0);
        if (end is < 0 or > LongestPath)
        {
            throw new FormatException();
        }

        var path = Encoding.ASCII.GetString(file.Slice(at, end));
        return path.Length == 0 || (path.All(character => character is > ' ' and <= '~') && path.EndsWith(".avfx", StringComparison.Ordinal))
            ? path
            : throw new FormatException();
    }

    private static IReadOnlyList<T> InTimeOrder<T>(List<T> keys, Func<T, float> time)
    {
        keys.Sort((one, other) => time(one).CompareTo(time(other)));
        return keys;
    }

    private static void Marked(ReadOnlySpan<byte> file, int at)
    {
        if (Unsigned(file, at) != DawntrailMarker)
        {
            throw new FormatException();
        }
    }

    private static float Time(ReadOnlySpan<byte> file, int at)
    {
        var time = Number(file, at);
        return time is >= 0f and <= TimeOfDay.SecondsPerDay ? time : throw new FormatException();
    }

    private static EnvColour ColourAt(ReadOnlySpan<byte> file, int key, int offsetAt)
    {
        var at = key + Signed(file, key + offsetAt);
        var bytes = Within(file, at, 8);
        return new EnvColour(
            new Vector3(bytes[0], bytes[1], bytes[2]) / byte.MaxValue,
            bytes[3] / (float)byte.MaxValue,
            Number(file, at + 4));
    }

    private static float Number(ReadOnlySpan<byte> file, int at)
    {
        var number = BinaryPrimitives.ReadSingleLittleEndian(Within(file, at, 4));
        return float.IsFinite(number) ? number : throw new FormatException();
    }

    private static int Signed(ReadOnlySpan<byte> file, int at) => BinaryPrimitives.ReadInt32LittleEndian(Within(file, at, 4));

    private static uint Unsigned(ReadOnlySpan<byte> file, int at) => BinaryPrimitives.ReadUInt32LittleEndian(Within(file, at, 4));

    private static ReadOnlySpan<byte> Within(ReadOnlySpan<byte> file, int at, int length) =>
        at >= 0 && at <= file.Length - length ? file.Slice(at, length) : throw new FormatException();
}
