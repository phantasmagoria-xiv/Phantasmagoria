using System.Numerics;
using System.Text.Json.Serialization;

namespace Phantasmagoria.Core.Environment;

// One of the two effects the game's weather renderer plays. Name is the file's name under the game's weather effect
// folder, so a scene can never point the renderer at any other file.
public sealed record WeatherEffectSlot(string Name)
{
    public const string Folder = "bgcommon/nature/vfx/eff/";
    public const string Extension = ".avfx";
    public const float LargestSize = 4f;
    public const float SmallestSize = 0.1f;
    public const float BrightestTint = 2f;
    public const int LongestName = 32;

    public Vector3 Tint { get; init; } = Vector3.One;

    public float Opacity { get; init; } = 1f;

    public float Size { get; init; } = 1f;

    [JsonIgnore]
    public string Path => $"{Folder}{Name}{Extension}";

    // Plain lowercase letters, digits and underscores, as every file in the folder is named.
    public static bool IsName(string? name) =>
        name is { Length: > 0 and <= LongestName } && name.All(letter => letter is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

    // The slot for a game path, or nothing for a path outside the weather effect folder.
    public static WeatherEffectSlot? Of(string path)
    {
        if (!path.StartsWith(Folder, StringComparison.Ordinal) || !path.EndsWith(Extension, StringComparison.Ordinal))
        {
            return null;
        }

        var name = path[Folder.Length..^Extension.Length];
        return IsName(name) ? new WeatherEffectSlot(name) : null;
    }

    // The slot as Lantern would accept it, or nothing when its name could name another file.
    public WeatherEffectSlot? Tidied()
    {
        if (!IsName(Name))
        {
            return null;
        }

        var tidied = this with
        {
            Tint = WeatherEffectsLook.Within(Tint, BrightestTint),
            Opacity = float.IsFinite(Opacity) ? Math.Clamp(Opacity, 0f, 1f) : 1f,
            Size = float.IsFinite(Size) ? Math.Clamp(Size, SmallestSize, LargestSize) : 1f,
        };
        return tidied == this ? this : tidied;
    }
}

// The effects a weather brings beyond its colours and particles: one that follows the camera (snow flurries, rain
// sheets) and one that stands over the stage (distant lightning, fog banks), played by the game's own weather renderer.
// A look that carries them speaks for both slots and the flashes together: a slot left empty plays nothing, so a
// borrowed clear sky stops the host's own snow.
public sealed record WeatherEffectsLook(WeatherEffectSlot? Near = null, WeatherEffectSlot? Far = null)
{
    public const float LongestFade = 10f;
    public const float UsualFade = 2f;

    // FlashRate is the game's own number, and despite its name it is the seconds between strikes, give or take a
    // tenth (ffxiv_dx11 0x14007E620). Each strike flickers a few times. Strikes are held at least this far apart, as
    // Lantern holds them, so that no second sees more than one strike's flickers.
    public const float SoonestFlashSeconds = 2f;
    public const float LatestFlashSeconds = 600f;

    public float FadeSeconds { get; init; } = UsualFade;

    // The game hides some weathers' near effect under roofs. A stage usually wants it everywhere.
    public bool HiddenUnderRoofs { get; init; }

    // Lightning's flashes of the whole sky. Held to each guest's consent to flashing and to any limit they set.
    public Vector3 FlashColour { get; init; }

    public float FlashRate { get; init; }

    [JsonIgnore]
    public bool IsEmpty => Near is null && Far is null && FlashRate <= 0f;

    // The game flashes only with a rate and a colour that is not black.
    [JsonIgnore]
    public bool Flashes => FlashRate > 0f && (FlashColour.X > 0f || FlashColour.Y > 0f || FlashColour.Z > 0f);

    // As Lantern would accept it: slots that could name another file are dropped and every number is held to its limits.
    public WeatherEffectsLook Tidied()
    {
        var tidied = new WeatherEffectsLook(Near?.Tidied(), Far?.Tidied())
        {
            FadeSeconds = float.IsFinite(FadeSeconds) ? Math.Clamp(FadeSeconds, 0f, LongestFade) : UsualFade,
            HiddenUnderRoofs = HiddenUnderRoofs,
            FlashColour = Within(FlashColour, WeatherEffectSlot.BrightestTint),
            FlashRate = float.IsFinite(FlashRate) && FlashRate > 0f ? Math.Clamp(FlashRate, SoonestFlashSeconds, LatestFlashSeconds) : 0f,
        };
        return tidied == this ? this : tidied;
    }

    internal static Vector3 Within(Vector3 colour, float most) =>
        float.IsFinite(colour.X + colour.Y + colour.Z) ? Vector3.Clamp(colour, Vector3.Zero, new Vector3(most)) : Vector3.One;
}

// Where a look was taken from, so hosts can see and revisit it. Guests never need it to draw the look. The hour is
// of the day, from 0 to 24, and only given when the look was taken at one.
public sealed record LookSource(string File, uint WeatherId, float? Hour = null)
{
    public const string Folder = "bgcommon/env/";
    public const int LongestFile = 160;
    public const float HoursPerDay = 24f;

    // The game's own environment file paths: plain lowercase, under its environment folder.
    public static bool IsFile(string? file) =>
        file is { Length: <= LongestFile }
        && file.StartsWith(Folder, StringComparison.Ordinal)
        && file.EndsWith(".envb", StringComparison.Ordinal)
        && !file.Contains("..", StringComparison.Ordinal)
        && !file.Contains("//", StringComparison.Ordinal)
        && file.All(letter => letter is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '.' or '/' or '-');

    public LookSource? Tidied()
    {
        if (!IsFile(File))
        {
            return null;
        }

        var hour = Hour is >= 0f and < HoursPerDay ? Hour : null;
        return hour == Hour ? this : this with { Hour = hour };
    }
}
