namespace Phantasmagoria.Ui;

internal enum GizmoAction
{
    Move,
    Turn,
    Scale,
}

internal sealed class SceneSelection
{
    public Guid? Selected { get; set; }

    public GizmoAction Action { get; set; } = GizmoAction.Move;

    public bool AlongWorldAxes { get; set; } = true;

    public bool GizmoShown { get; set; } = true;
}
