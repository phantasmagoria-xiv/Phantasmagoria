using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Ui.Widgets;

internal static class PlainWords
{
    private static readonly (SuspendReasons Reason, string Words)[] Reasons =
    [
        (SuspendReasons.NotLoggedIn, "not logged in"),
        (SuspendReasons.ChangingZone, "changing zone"),
        (SuspendReasons.Combat, "in combat"),
        (SuspendReasons.Duty, "in a duty"),
        (SuspendReasons.Cutscene, "in a cutscene"),
        (SuspendReasons.PvP, "in PvP"),
        (SuspendReasons.GPose, "in group pose"),
        (SuspendReasons.ArrangingHousing, "arranging housing"),
        (SuspendReasons.Panic, "turned off by you"),
        (SuspendReasons.CrashRecovery, "off after a crash"),
    ];

    public static string Of(SuspendReasons reasons)
    {
        var words = Reasons.Where(entry => reasons.HasFlag(entry.Reason)).Select(entry => entry.Words).ToArray();
        return words.Length == 0 ? reasons.ToString() : string.Join(", ", words);
    }

    public static string Of(CapabilityId id) => id switch
    {
        CapabilityId.EnvironmentOverride => "Sky, fog and ambient light",
        CapabilityId.TimeAndWeather => "Time of day and weather",
        CapabilityId.Furnishing => "Furnishings",
        CapabilityId.Light => "Lights",
        CapabilityId.Effect => "Effects",
        CapabilityId.FreeStandingCharacterEffect => "Status effects placed in the world",
        CapabilityId.ColourGrade => "Colour grade",
        CapabilityId.WeatherEffects => "Weather effects",
        _ => id.ToString(),
    };

    public static string Of(CapabilityState state) => state switch
    {
        CapabilityState.Unresolved => "Not checked yet",
        CapabilityState.SignatureMissing => "Not found in this game version",
        CapabilityState.AwaitingSelfTest => "Ready, not used yet",
        CapabilityState.Available => "Working",
        CapabilityState.Faulted => "Stopped after an error",
        _ => state.ToString(),
    };
}
