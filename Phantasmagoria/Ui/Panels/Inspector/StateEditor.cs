using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// Tries a furnishing's states where it stands, for this player alone. A cue is what switches it for everyone.
internal sealed class StateEditor(Workbench bench, FurnishingCatalogue catalogue, FurnishingStage stage)
{
    private const string AsTheShowHasIt = "As the show has it";

    public bool HasStatesFor(SelectionFacts facts) => facts.IsSingle && StatesOfTheSelection() is { States.CanBeSwitched: true };

    // Brief, for the card of the selection, is the row alone.
    public void Draw(bool brief = false)
    {
        if (StatesOfTheSelection() is not var (id, states))
        {
            return;
        }

        var tried = stage.StateTriedOn(id);
        using (var grid = new PropertyGrid("state"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Try", "Only you see it. To switch it for everyone, use a Furnishing state track in a cue.");
                using var combo = ImRaii.Combo("##state", tried is { } shown ? states.NameOf(shown) : AsTheShowHasIt);
                if (combo)
                {
                    if (ImGui.Selectable(AsTheShowHasIt, tried is null))
                    {
                        stage.Try(id, null);
                    }

                    foreach (var state in states.All)
                    {
                        if (ImGui.Selectable($"{states.NameOf(state.Index)}##{state.Index}", state.Index == tried))
                        {
                            stage.Try(id, state.Index);
                        }
                    }
                }
            }
        }

        if (tried is not null && !brief)
        {
            Kit.MutedWrapped("Only you see this preview.");
        }
    }

    private (Guid Id, FurnishingStates States)? StatesOfTheSelection() =>
        bench.Selection.Selected is { } id && bench.Scene.Furnishings.Find(furnishing => furnishing.Id == id) is { } furnishing
            ? (id, catalogue.StatesOf(furnishing.Model))
            : null;
}
