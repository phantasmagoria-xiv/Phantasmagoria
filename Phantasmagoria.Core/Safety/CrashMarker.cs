namespace Phantasmagoria.Core.Safety;

public sealed class CrashMarker
{
    private readonly string markerPath;

    public CrashMarker(string markerPath)
    {
        this.markerPath = markerPath;
        PreviousSessionEndedWhileLive = File.Exists(markerPath);
    }

    public bool PreviousSessionEndedWhileLive { get; private set; }

    public void AcknowledgeCrash()
    {
        PreviousSessionEndedWhileLive = false;
        MarkIdle();
    }

    public void MarkLive()
    {
        if (!File.Exists(markerPath))
        {
            File.WriteAllText(markerPath, DateTimeOffset.UtcNow.ToString("O"));
        }
    }

    public void MarkIdle() => File.Delete(markerPath);
}
