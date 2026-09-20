using System.Numerics;

namespace Phantasmagoria.Core.Environment;

// One of the two effects the game's weather renderer plays. Name is the file's name under the game's weather effect
// folder, so a scene can never point the renderer at any other file.
public sealed record WeatherEffectSlot(string Name)
{
    public const string Folder = "bgcommon/nature/vfx/eff/";
    public const float LargestSize = 4f;

    public Vector3 Tint { get; init; } = Vector3.One;

    public float Opacity { get; init; } = 1f;

    public float Size { get; init; } = 1f;

    public string Path => $"{Folder}{Name}.avfx";
}

// The effects a weather brings beyond its colours and particles: one that follows the camera (snow flurries, rain
// sheets) and one that stands over the stage (distant lightning, fog banks), played by the game's own weather renderer.
public sealed record WeatherEffectsLook(WeatherEffectSlot? Near = null, WeatherEffectSlot? Far = null)
{
    public const float LongestFade = 10f;

    public float FadeSeconds { get; init; } = 2f;

    // The game hides some weathers' near effect under roofs. A stage usually wants it everywhere.
    public bool HiddenUnderRoofs { get; init; }

    // Lightning's flashes of the whole sky. Held to the flash rules and to each guest's consent to flashing.
    public Vector3 FlashColour { get; init; }

    public float FlashRate { get; init; }

    public bool IsEmpty => Near is null && Far is null && FlashRate <= 0f;
}

// Where a look was taken from, so hosts can see and revisit it. Guests never need it to draw the look.
public sealed record LookSource(string File, uint WeatherId, float? Hour = null);
