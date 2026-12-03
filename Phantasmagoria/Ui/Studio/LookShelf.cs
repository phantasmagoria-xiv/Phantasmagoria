using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui.Studio;

// The looks a stage can wear, for the tool row and the command box: the starters and the saved ones.
// A look is an environment only. Everything on a stage is kept as a saved stage.
internal sealed class LookShelf(Workbench bench, EnvironmentBoard board, LookStore store)
{
    public IReadOnlyList<SavedLook> Saved => store.Library.Looks;

    public string? WhyNot =>
        board.WhyHeld ?? bench.WhyNoEditing(CapabilityId.EnvironmentOverride);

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
        bench.Say($"Now using {look.Name}.");
    }

    public void Wear(StarterLook starter)
    {
        board.FollowTheScene();
        board.Desk.Wear(starter.Channels);
        board.WriteChanges();
        bench.Say($"Now using {starter.Name}.");
    }
}
