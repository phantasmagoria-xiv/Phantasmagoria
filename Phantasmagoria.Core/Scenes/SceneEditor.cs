using System.Collections.Immutable;

namespace Phantasmagoria.Core.Scenes;

// A gesture names the edits that make one undo step. Most end when the mouse and keys are let go;
// one that is several separate actions (a new folder then named, a tempo tapped out) says so.
public static class Gesture
{
    private const string Lasting = "across actions: ";

    public static string AcrossActions(string name) => Lasting + name;

    public static bool OutlastsBeingLetGo(string? gesture) => gesture is not null && gesture.StartsWith(Lasting, StringComparison.Ordinal);
}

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

    // The items the host has locked on this stage. No edit made here moves, changes, regroups or removes them;
    // undo, redo and what other hosts send are not edits made here.
    public Func<IReadOnlySet<Guid>> Locked { get; set; } = () => ImmutableHashSet<Guid>.Empty;

    // How many locked items the last edit would have changed, had they not been locked.
    public int LockedLeftAlone { get; private set; }

    // The stage's own limits on an edit, past the budget every scene keeps: an open-world stage holds as much as its size allows.
    public Func<Scene, Scene, bool> StageAdmits { get; set; } = (_, _) => true;

    public bool Apply(Func<Scene, Scene> change, string? gesture = null)
    {
        (var changed, LockedLeftAlone) = Current.KeepingLocked(change(Current), Locked());
        if (changed == Current)
        {
            return true;
        }

        if (!SceneBudget.Admits(changed) || !StageAdmits(Current, changed))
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
    // Every step remembered here is a whole scene from before it, so undoing one would take their change back too: the steps are let go.
    public void Receive(Scene scene)
    {
        if (scene == Current)
        {
            return;
        }

        undoable.Clear();
        redoable.Clear();
        lastGesture = null;
        Show(scene);
    }

    // Nothing is held any longer: the next edit starts a new undo step even when it names the gesture of the last one.
    public void LetGo()
    {
        if (!Gesture.OutlastsBeingLetGo(lastGesture))
        {
            lastGesture = null;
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
