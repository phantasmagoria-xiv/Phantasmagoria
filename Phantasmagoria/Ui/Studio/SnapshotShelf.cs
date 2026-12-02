using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui.Studio;

// The saved stages of the stage the host stands on, a house or a Projection Anchor, for the scene menu and the command box:
// everything on it to come back to, taken as a snapshot. The environment alone is kept as a look, in the Environment panel.
internal sealed class SnapshotShelf(Workbench bench, SnapshotStore store, Func<bool> editsAreSentLive)
{
    private static readonly SnapshotLibrary None = new();

    private (Scene Scene, SnapshotLibrary Library, int Saves, string? Name) worn;
    private int saves;

    public SnapshotLibrary Library => bench.Stage is { } stage && !bench.IsClosed ? store.LibraryOf(stage.Key) : None;

    public string? WhyNot => bench.WhyNoEditing();

    // The saved stage the stage is just now, unchanged. Worked out again only when the scene or the saved stages change.
    public string? WornName
    {
        get
        {
            var (scene, library) = (bench.Scene, Library);
            if (!ReferenceEquals(worn.Scene, scene) || !ReferenceEquals(worn.Library, library) || worn.Saves != saves)
            {
                worn = (scene, library, saves, library.Snapshots.FirstOrDefault(snapshot => snapshot.IsWornBy(scene))?.Name);
            }

            return worn.Name;
        }
    }

    // Keeps everything on the stage as it stands, with how the outliner is arranged. A saved stage of the same name is replaced.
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

        Library.Save(name, bench.Scene, bench.Kept);
        saves++;
        if (store.Persist(stage.Key))
        {
            bench.Say($"Saved {name.Trim()}.");
        }
        else
        {
            bench.Say("Couldn't save the stage.", isBad: true);
        }
    }

    // The stage becomes the saved one in one edit: one step to undo, and sent like any other edit while editing live.
    public void Open(SceneSnapshot snapshot)
    {
        if (snapshot.WhyNotRestoredOver(bench.Scene, editsAreSentLive(), bench.Site) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        if (bench.Apply(_ => snapshot.Scene))
        {
            bench.Keep(_ => snapshot.OutlineFor(snapshot.Scene));
            var off = snapshot.LeftOffBy(bench.Site);
            bench.Say(off > 0
                ? $"Opened {snapshot.Name}. {off} {(off == 1 ? "item" : "items")} off this anchor left out."
                : $"Opened {snapshot.Name}.");
        }
    }

    public void Delete(SceneSnapshot snapshot)
    {
        if (bench.Stage is { } stage)
        {
            Library.Remove(snapshot.Name);
            saves++;
            store.Persist(stage.Key);
            bench.Say($"Deleted {snapshot.Name}.");
        }
    }
}
