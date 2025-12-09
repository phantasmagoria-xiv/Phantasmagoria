using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Ui;

internal sealed class FurnishingSection(
    CapabilityRegistry capabilities,
    FurnishingCatalogue catalogue,
    FurnishingStage stage,
    SceneRealiser realiser,
    IObjectTable objects) : IProofSection
{
    private const int SearchResultLimit = 12;
    private const int LargestBatch = 200;

    private string searchText = "candle";
    private CatalogueEntry? chosen;
    private int count = 1;
    private float spacing = 0.6f;
    private bool lastAddWasRefused;

    public string Title => "Furnishings";

    public void Draw()
    {
        var canEdit = capabilities.IsUsable(CapabilityId.Furnishing) && realiser.Stage is not null && objects.LocalPlayer is not null;
        using (new DisabledUnless(canEdit))
        {
            DrawCatalogueSearch();
            DrawPlacementControls();
        }

        if (lastAddWasRefused)
        {
            ImGui.Text($"Not added: a stage holds at most {SceneBudget.Furnishings} furnishings.");
        }

        ImGui.Text($"In scene {realiser.Editor.Current.Furnishings.Count}, live {stage.LiveCount}, loaded {stage.LoadedCount}");
        ImGui.Text($"Spawned {stage.TotalSpawned}, destroyed {stage.TotalDestroyed}, failed {stage.FailedSpawns}");
    }

    private void DrawCatalogueSearch()
    {
        ImGui.InputText("Search furnishings", ref searchText, 64);
        foreach (var entry in catalogue.Search(searchText, SearchResultLimit))
        {
            if (ImGui.Selectable($"{entry.Name}  [{entry.Model.Kind} {entry.Model.ModelKey}]", entry == chosen))
            {
                chosen = entry;
            }
        }
    }

    private void DrawPlacementControls()
    {
        ImGui.SliderInt("Count##furnishing", ref count, 1, LargestBatch);
        ImGui.SliderFloat("Spacing##furnishing", ref spacing, 0.2f, 3f);

        using (new DisabledUnless(chosen is not null))
        {
            if (ImGui.Button("Add at my feet##furnishing") && chosen is not null && objects.LocalPlayer is { } player)
            {
                var added = GridFormation.Around(player.Position, count, spacing)
                    .Select(placement => new SceneFurnishing(Guid.NewGuid(), chosen.Model, placement));
                lastAddWasRefused = !realiser.Editor.Apply(scene => scene with { Furnishings = scene.Furnishings.AddRange(added) });
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Remove all##furnishing"))
        {
            realiser.Editor.Apply(scene => scene with { Furnishings = [] });
        }
    }
}
