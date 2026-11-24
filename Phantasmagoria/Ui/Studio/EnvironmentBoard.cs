using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Diagnostics;

namespace Phantasmagoria.Ui.Studio;

// Keeps the environment desk and the scene in step: the desk follows the scene before a panel draws, and writes its changes after.
internal sealed class EnvironmentBoard(Workbench bench, EnvironmentDirector director, RemoteDirection remote)
{
    public EnvironmentDesk Desk { get; } = new();

    private const string HeldBy = "Environment held elsewhere.";

    public string? WhyHeld => remote.Held is null ? null : HeldBy;

    public EnvironmentSample RealWorld => director.LastReal;

    public float RealDayTimeSeconds => director.LastRealDayTimeSeconds;

    // The zone whose environment is on the desk. With none, it is the scene's own.
    public Guid? Zone { get; set; }

    private EnvironmentOverride InTheScene =>
        Zone is { } id ? bench.Scene.ZoneWith(id)?.Look ?? EnvironmentOverride.Nothing : bench.Scene.Environment;

    public void FollowTheScene() => Desk.Follow(InTheScene);

    public void WriteChanges()
    {
        if (bench.Stage is null || WhyHeld is not null || Desk.ToWrite() is not { } edited)
        {
            return;
        }

        if (Zone is { } id)
        {
            bench.Apply(scene => scene.Rezoned(id, zone => zone with { Look = edited }), gesture: $"zone environment {id}");
        }
        else
        {
            bench.Apply(scene => scene with { Environment = edited }, gesture: "environment");
        }
    }

    public void CopyTheRealWorld() => Desk.CopyTheRealWorld(director.LastReal, director.LastRealDayTimeSeconds);
}
