using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Ui;

internal sealed class EffectSection(
    CapabilityRegistry capabilities,
    EffectCatalogue catalogue,
    EffectStage stage,
    SceneRealiser realiser,
    SceneSelection selection,
    PlacementTool placement,
    IObjectTable objects) : IProofSection
{
    private const int SearchResultLimit = 12;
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
        using (new DisabledUnless(capabilities.IsUsable(CapabilityId.Effect) && realiser.Stage is not null && objects.LocalPlayer is not null))
        {
            DrawCatalogueSearch();
            DrawSpawnControls();
        }

        ImGui.Text($"In scene {realiser.Editor.Current.Effects.Count}, live {stage.LiveCount}, spawned {stage.TotalSpawned}, destroyed {stage.TotalDestroyed}, loop refreshes {stage.LoopRefreshes}");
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

    private void AddAround(Vector3 centre)
    {
        if (chosen is null)
        {
            return;
        }

        var added = GridFormation.Around(centre, count, spacing)
            .Select(spot => new SceneEffect(Guid.NewGuid(), chosen.Path, spot.Position))
            .ToArray();
        if (realiser.Editor.Apply(scene => scene with { Effects = scene.Effects.AddRange(added) }))
        {
            selection.Selected = added[^1].Id;
        }
    }

    private void DrawSpawnControls()
    {
        ImGui.SliderInt("Count##effect", ref count, 1, SceneBudget.Effects);
        ImGui.SliderFloat("Spacing##effect", ref spacing, 0.5f, 6f);

        using (new DisabledUnless(chosen is not null))
        {
            if (ImGui.Button("Add at my feet##effect") && objects.LocalPlayer is { } player)
            {
                AddAround(player.Position);
            }

            ImGui.SameLine();
            if (placement.IsArmedBy(this))
            {
                if (ImGui.Button("Stop placing##effect"))
                {
                    placement.Disarm();
                }
            }
            else if (ImGui.Button("Place by clicking##effect"))
            {
                placement.Arm(this, chosen?.Name ?? "effect", AddAround);
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Remove all##effect"))
        {
            realiser.Editor.Apply(scene => scene with { Effects = [] });
        }
    }
}
