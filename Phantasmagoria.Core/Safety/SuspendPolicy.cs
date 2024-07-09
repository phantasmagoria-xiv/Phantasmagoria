namespace Phantasmagoria.Core.Safety;

public static class SuspendPolicy
{
    public static SuspendReasons Evaluate(PlayContext context, bool panicLatched, bool recoveringFromCrash)
    {
        var reasons = SuspendReasons.None;

        if (!context.IsLoggedIn) reasons |= SuspendReasons.NotLoggedIn;
        if (context.IsChangingZone) reasons |= SuspendReasons.ChangingZone;
        if (context.IsInCombat) reasons |= SuspendReasons.Combat;
        if (context.IsInDuty) reasons |= SuspendReasons.Duty;
        if (context.IsWatchingCutscene) reasons |= SuspendReasons.Cutscene;
        if (context.IsInPvP) reasons |= SuspendReasons.PvP;
        if (context.IsInGPose) reasons |= SuspendReasons.GPose;
        if (context.IsArrangingHousing) reasons |= SuspendReasons.ArrangingHousing;
        if (panicLatched) reasons |= SuspendReasons.Panic;
        if (recoveringFromCrash) reasons |= SuspendReasons.CrashRecovery;

        return reasons;
    }
}
