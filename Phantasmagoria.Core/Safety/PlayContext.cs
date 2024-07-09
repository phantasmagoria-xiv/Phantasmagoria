namespace Phantasmagoria.Core.Safety;

public readonly record struct PlayContext(
    bool IsLoggedIn,
    bool IsChangingZone,
    bool IsInCombat,
    bool IsInDuty,
    bool IsWatchingCutscene,
    bool IsInPvP,
    bool IsInGPose,
    bool IsArrangingHousing);
