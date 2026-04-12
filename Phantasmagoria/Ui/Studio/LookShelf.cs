using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui.Studio;

// The looks a stage can wear, for the tool row and the command box: the starters, the saved ones, and saving a new one.
internal sealed class LookShelf(Workbench bench, EnvironmentBoard board, LookStore store)
{
    public IReadOnlyList<SavedLook> Saved => store.Library.Looks;

    public string? WhyNot =>
        board.IsHeldElsewhere ? "The environment is held elsewhere right now." : bench.WhyNoEditing(CapabilityId.EnvironmentOverride);

    // The saved look the stage wears just now, when it wears one unchanged.
    public string? WornName
    {
        get
        {
            if (bench.IsClosed || bench.Scene.Environment.IsEmpty)
            {
                return null;
            }

            board.FollowTheScene();
            return EnvironmentDesk.LookGroups.All(board.Desk.IsOn) ? Saved.FirstOrDefault(look => look.Look == board.Desk.Draft)?.Name : null;
        }
    }

    public void Wear(SavedLook look)
    {
        board.FollowTheScene();
        board.Desk.Wear(look.Look);
        board.WriteChanges();
        bench.Say($"The stage now uses {look.Name}.");
    }

    public void Wear(StarterLook starter)
    {
        board.FollowTheScene();
        board.Desk.Wear(starter.Channels);
        board.WriteChanges();
        bench.Say($"The stage now uses {starter.Name}.");
    }

    public string NextSnapshotName()
    {
        for (var number = Saved.Count + 1; ; number++)
        {
            var name = $"Snapshot {number}";
            if (!Saved.Any(look => string.Equals(look.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return name;
            }
        }
    }

    // Saves the stage's environment as it stands, every group of it. A look of the same name is replaced.
    public void Snapshot(string name)
    {
        board.FollowTheScene();
        store.Library.Save(name, board.Desk.Draft);
        store.Persist();
        bench.Say($"Saved the look {name.Trim()}.");
    }
}
