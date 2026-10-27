using System.Numerics;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Core.Environment;

// What one frame hands the game's weather renderer for a look: the files by path, the tints with the opacity folded in
// (the renderer takes no opacity of its own, and a fainter tint is the nearest it has), the sizes and fade, which roof
// test the near effect fades by, and the lightning only as the guest allows.
public readonly record struct WeatherSlots(
    string? NearPath,
    Vector3 NearTint,
    float NearSize,
    string? FarPath,
    Vector3 FarTint,
    float FarSize,
    float FadeSeconds,
    byte RoofTest,
    Vector3 FlashColour,
    float FlashRate)
{
    // The first of the game's two roof tests, the one all but a handful of its weathers use.
    public const byte UsualRoofTest = 1;

    public static WeatherSlots For(WeatherEffectsLook look, bool flashingGranted, FlashLimit limit)
    {
        var tidied = look.Tidied();
        var flashRate = FlashLimiter.LightningSecondsBetweenStrikes(tidied.Flashes ? tidied.FlashRate : 0f, flashingGranted, limit);
        return new WeatherSlots(
            tidied.Near?.Path,
            Lit(tidied.Near),
            tidied.Near?.Size ?? 1f,
            tidied.Far?.Path,
            Lit(tidied.Far),
            tidied.Far?.Size ?? 1f,
            tidied.FadeSeconds,
            tidied.HiddenUnderRoofs ? UsualRoofTest : (byte)0,
            flashRate > 0f ? tidied.FlashColour : Vector3.Zero,
            flashRate);
    }

    // An emptied slot still tints the effect fading out of it, so it is left white rather than cut to black.
    private static Vector3 Lit(WeatherEffectSlot? slot) => slot is null ? Vector3.One : slot.Tint * slot.Opacity;
}
