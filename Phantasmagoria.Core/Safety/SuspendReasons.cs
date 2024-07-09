namespace Phantasmagoria.Core.Safety;

[Flags]
public enum SuspendReasons
{
    None = 0,
    NotLoggedIn = 1 << 0,
    ChangingZone = 1 << 1,
    Combat = 1 << 2,
    Duty = 1 << 3,
    Cutscene = 1 << 4,
    PvP = 1 << 5,
    GPose = 1 << 6,
    ArrangingHousing = 1 << 7,
    Panic = 1 << 8,
    CrashRecovery = 1 << 9,
}
