using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Interop.Furnishing;

namespace Phantasmagoria.Ui;

internal sealed class FurnishingSection(
    CapabilityRegistry capabilities,
    FurnishingCatalogue catalogue,
    FurnishingStage stage,
    IObjectTable objects) : IProofSection
{
    private const int SearchResultLimit = 12;
    private const int SoakBatchSize = 200;

    private string searchText = "candle";
    private CatalogueEntry? chosen;
    private int count = 1;
    private float spacing = 0.6f;

    public string Title => "Furnishings";

    public void Draw()
    {
        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.Furnishing) && objects.LocalPlayer is not null))
        {
            DrawCatalogueSearch();
            DrawSpawnControls();
        }

        ImGui.Text($"Live {stage.LiveCount}, loaded {stage.LoadedCount}");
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

    private void DrawSpawnControls()
    {
        ImGui.SliderInt("Count##furnishing", ref count, 1, SoakBatchSize);
        ImGui.SliderFloat("Spacing##furnishing", ref spacing, 0.2f, 3f);

        using (new DisabledUnless(chosen is not null))
        {
            if (ImGui.Button("Spawn at my feet##furnishing") && chosen is not null && objects.LocalPlayer is { } player)
            {
                stage.Spawn(chosen.Model, GridFormation.Around(player.Position, count, spacing));
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Destroy all##furnishing"))
        {
            stage.DestroyAll("destroy button");
        }
    }
}
