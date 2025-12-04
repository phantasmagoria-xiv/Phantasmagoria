using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Interop.Effects;

namespace Phantasmagoria.Ui;

internal sealed class EffectSection(
    CapabilityRegistry capabilities,
    EffectCatalogue catalogue,
    EffectStage stage,
    IObjectTable objects) : IProofSection
{
    private const int SearchResultLimit = 12;
    private const int MaximumBatch = 48;
    private static readonly EffectSource[] Sources = Enum.GetValues<EffectSource>();

    private readonly string[] sourceLabels = Sources.Select(source => $"{source} ({catalogue.CountFrom(source)})").ToArray();
    private int sourceIndex = Array.IndexOf(Sources, EffectSource.GroundMarker);
    private string searchText = string.Empty;
    private EffectEntry? chosen;
    private int count = 1;
    private float spacing = 1.5f;

    public string Title => "Effects";

    public void Draw()
    {
        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.Effect) && objects.LocalPlayer is not null))
        {
            DrawCatalogueSearch();
            DrawSpawnControls();
        }

        ImGui.Text($"Live {stage.LiveCount}, spawned {stage.TotalSpawned}, destroyed {stage.TotalDestroyed}, loop refreshes {stage.LoopRefreshes}");
    }

    private void DrawCatalogueSearch()
    {
        ImGui.Combo("Effect source", ref sourceIndex, sourceLabels, sourceLabels.Length);
        ImGui.InputTextWithHint("Search effects", "name contains…", ref searchText, 64);

        foreach (var entry in catalogue.Search(Sources[sourceIndex], searchText, SearchResultLimit))
        {
            if (ImGui.Selectable($"{entry.Name}##{entry.Path}", entry == chosen))
            {
                chosen = entry;
            }
        }

        ImGui.Text(chosen is null ? "Nothing selected" : $"Selected: {chosen.Path}");
    }

    private void DrawSpawnControls()
    {
        ImGui.SliderInt("Count##effect", ref count, 1, MaximumBatch);
        ImGui.SliderFloat("Spacing##effect", ref spacing, 0.5f, 6f);

        using (new DisabledUnless(chosen is not null))
        {
            if (ImGui.Button("Spawn at my feet##effect") && chosen is not null && objects.LocalPlayer is { } player)
            {
                stage.Spawn(chosen.Path, GridFormation.Around(player.Position, count, spacing).Select(placement => placement.Position));
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Destroy all##effect"))
        {
            stage.DestroyAll("destroy button");
        }
    }
}
