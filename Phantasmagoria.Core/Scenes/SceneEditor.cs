namespace Phantasmagoria.Core.Scenes;

public sealed class SceneEditor
{
    private const int HistoryLimit = 100;

    private readonly LinkedList<Scene> undoable = new();
    private readonly Stack<Scene> redoable = new();
    private string? lastGesture;

    public Scene Current { get; private set; } = Scene.Empty;

    public int Revision { get; private set; }

    public bool CanUndo => undoable.Count > 0;

    public bool CanRedo => redoable.Count > 0;

    public bool Apply(Func<Scene, Scene> change, string? gesture = null)
    {
        var changed = change(Current);
        if (changed == Current)
        {
            return true;
        }

        if (!SceneBudget.Admits(changed))
        {
            return false;
        }

        var continuesLastGesture = gesture is not null && gesture == lastGesture && CanUndo;
        if (!continuesLastGesture)
        {
            Remember(Current);
        }

        redoable.Clear();
        lastGesture = gesture;
        Show(changed);
        return true;
    }

    public void Undo()
    {
        if (!CanUndo)
        {
            return;
        }

        redoable.Push(Current);
        Show(undoable.Last!.Value);
        undoable.RemoveLast();
        lastGesture = null;
    }

    public void Redo()
    {
        if (!CanRedo)
        {
            return;
        }

        Remember(Current);
        Show(redoable.Pop());
        lastGesture = null;
    }

    public void Open(Scene scene)
    {
        undoable.Clear();
        redoable.Clear();
        lastGesture = null;
        Show(scene);
    }

    // A change made by someone else: shown at once, and never an undo step of this editor's.
    public void Receive(Scene scene)
    {
        if (scene != Current)
        {
            Show(scene);
        }
    }

    private void Remember(Scene scene)
    {
        undoable.AddLast(scene);
        if (undoable.Count > HistoryLimit)
        {
            undoable.RemoveFirst();
        }
    }

    private void Show(Scene scene)
    {
        Current = scene;
        Revision++;
    }
}
