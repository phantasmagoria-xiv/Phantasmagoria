using Phantasmagoria.Core.Safety;

namespace Phantasmagoria.Ui.Studio;

// The way back to the game as it really is, and from there to scenes again.
internal sealed class RealWorldSwitch(PanicLatch panic, CrashMarker crashMarker)
{
    public bool ScenesAreHeldBack => panic.IsEngaged || crashMarker.PreviousSessionEndedWhileLive;

    public void Restore() => panic.Engage();

    public void AllowScenesAgain()
    {
        panic.Release();
        crashMarker.AcknowledgeCrash();
    }
}
