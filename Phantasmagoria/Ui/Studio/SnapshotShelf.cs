using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui.Studio;

// The snapshots of the stage the host stands on, for the tool row and the command box: whole scenes to come back to.
// A look is an environment only, and lives on the look shelf.
internal sealed class SnapshotShelf(Workbench bench, SnapshotStore store, Func<bool> editsAreSentLive)
{
    private static readonly SnapshotLibrary None = new();

    public SnapshotLibrary Library => bench.Stage is { } stage && !bench.IsClosed ? store.LibraryOf(stage.Key) : None;

    public string? WhyNot => bench.WhyNoEditing();

    // Keeps the whole scene as it stands. A snapshot of the same name is replaced.
    public void Save(string name)
    {
        if (bench.Stage is not { } stage || bench.IsClosed)
        {
            return;
        }

        if (Library.WhyNotSaved(name) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        Library.Save(name, bench.Scene);
        if (store.Persist(stage.Key))
        {
            bench.Say($"Saved the snapshot {name.Trim()}: the whole scene.");
        }
        else
        {
            bench.Say("The snapshot could not be saved on this computer.", isBad: true);
        }
    }

    // The scene becomes the snapshot in one edit: one step to undo, and sent like any other edit while editing live.
    public void Restore(SceneSnapshot snapshot)
    {
        if (snapshot.WhyNotRestoredOver(bench.Scene, editsAreSentLive()) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        if (bench.Apply(_ => snapshot.Scene))
        {
            bench.Say($"Restored {snapshot.Name}. Undo brings back what was here.");
        }
    }

    public void Delete(SceneSnapshot snapshot)
    {
        if (bench.Stage is { } stage)
        {
            Library.Remove(snapshot.Name);
            store.Persist(stage.Key);
            bench.Say($"Deleted the snapshot {snapshot.Name}.");
        }
    }
}
