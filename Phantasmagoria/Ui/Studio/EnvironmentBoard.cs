using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Diagnostics;

namespace Phantasmagoria.Ui.Studio;

// Keeps the environment desk and the scene in step: the desk follows the scene before a panel draws, and writes its changes after.
internal sealed class EnvironmentBoard(Workbench bench, EnvironmentDirector director, RemoteDirection remote)
{
    public EnvironmentDesk Desk { get; } = new();

    public bool IsHeldElsewhere => remote.Held is not null;

    public EnvironmentSample RealWorld => director.LastReal;

    public float RealDayTimeSeconds => director.LastRealDayTimeSeconds;

    public void FollowTheScene() => Desk.Follow(bench.Scene.Environment);

    public void WriteChanges()
    {
        if (bench.Stage is not null && !IsHeldElsewhere && Desk.ToWrite() is { } edited)
        {
            bench.Apply(scene => scene with { Environment = edited }, gesture: "environment");
        }
    }

    public void CopyTheRealWorld() => Desk.CopyTheRealWorld(director.LastReal, director.LastRealDayTimeSeconds);
}
