using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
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
    SceneSelection selection,
    PlacementTool placement,
    ITextureProvider textures,
    IObjectTable objects) : IProofSection
{
    private const int SearchResultLimit = 12;
    private static readonly Vector2 IconSize = new(32f, 32f);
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
        ImGui.Text($"Spawned {stage.TotalSpawned}, destroyed {stage.TotalDestroyed}, failed {stage.FailedSpawns}, kept out {stage.KeptOutByTheAllowlist}");
        ImGui.Text($"Catalogue: {catalogue.AllowedCount} allowed, {catalogue.KeptOut.Count} kept out for having no in-game source.");
    }

    private void DrawCatalogueSearch()
    {
        ImGui.InputText("Search furnishings", ref searchText, 64);
        foreach (var entry in catalogue.Search(searchText, SearchResultLimit))
        {
            ImGui.Image(textures.GetFromGameIcon(new GameIconLookup(entry.IconId)).GetWrapOrEmpty().Handle, IconSize);
            ImGui.SameLine();
            var label = $"{entry.Name}  [{entry.Model.Kind} {entry.Model.ModelKey}]";
            if (ImGui.Selectable(label, entry == chosen, ImGuiSelectableFlags.None, new Vector2(0f, IconSize.Y)))
            {
                chosen = entry;
            }
        }
    }

    private void AddAround(Vector3 centre)
    {
        if (chosen is null)
        {
            return;
        }

        var added = GridFormation.Around(centre, count, spacing)
            .Select(spot => new SceneFurnishing(Guid.NewGuid(), chosen.Model, spot))
            .ToArray();
        lastAddWasRefused = !realiser.Editor.Apply(scene => scene with { Furnishings = scene.Furnishings.AddRange(added) });
        if (!lastAddWasRefused)
        {
            selection.Selected = added[^1].Id;
        }
    }

    private void DrawPlacementControls()
    {
        ImGui.SliderInt("Count##furnishing", ref count, 1, LargestBatch);
        ImGui.SliderFloat("Spacing##furnishing", ref spacing, 0.2f, 3f);

        using (new DisabledUnless(chosen is not null))
        {
            if (ImGui.Button("Add at my feet##furnishing") && objects.LocalPlayer is { } player)
            {
                AddAround(player.Position);
            }

            ImGui.SameLine();
            if (placement.IsArmedBy(this))
            {
                if (ImGui.Button("Stop placing##furnishing"))
                {
                    placement.Disarm();
                }
            }
            else if (ImGui.Button("Place by clicking##furnishing"))
            {
                placement.Arm(this, chosen?.Name ?? "furnishing", AddAround);
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Remove all##furnishing"))
        {
            realiser.Editor.Apply(scene => scene with { Furnishings = [] });
        }
    }
}
