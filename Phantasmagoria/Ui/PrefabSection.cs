using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Interop.Staging;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Ui;

internal sealed class PrefabSection(
    SceneRealiser realiser,
    SceneSelection selection,
    FurnishingCatalogue catalogue,
    PrefabStore store,
    PlacementTool placement,
    IObjectTable objects) : IProofSection
{
    private const int NameBytes = GroupName.Longest * 4;

    private string name = string.Empty;
    private Prefab? chosen;
    private string? outcome;

    public string Title => "Prefabs";

    private SceneEditor Editor => realiser.Editor;

    public void Draw()
    {
        using (new DisabledUnless(realiser.Stage is not null && objects.LocalPlayer is not null))
        {
            DrawSaving();
            DrawLibrary();
        }

        if (outcome is not null)
        {
            ImGui.Text(outcome);
        }
    }

    private void DrawSaving()
    {
        var ids = selection.All.ToHashSet();
        var groupSelected = Editor.Current.GroupSharedBy(ids);
        ImGui.InputTextWithHint("Prefab name", groupSelected ?? "a short name", ref name, NameBytes);

        var label = GroupName.Clean(name) ?? groupSelected;
        using (new DisabledUnless(label is not null && ids.Count > 0))
        {
            if (ImGui.Button($"Save the selection as a prefab ({ids.Count} items)") && label is not null && Prefab.Of(label, Editor.Current, ids) is { } prefab)
            {
                store.Library.Save(prefab);
                store.Persist();
                chosen = prefab;
                outcome = $"Saved {prefab.Name}.";
            }
        }
    }

    private void DrawLibrary()
    {
        if (ImGui.BeginCombo("Saved prefabs", chosen is null ? $"{store.Library.Prefabs.Count} saved" : Describe(chosen)))
        {
            foreach (var prefab in store.Library.Prefabs)
            {
                if (ImGui.Selectable(Describe(prefab), prefab == chosen))
                {
                    chosen = prefab;
                }
            }

            ImGui.EndCombo();
        }

        using (new DisabledUnless(chosen is not null))
        {
            if (ImGui.Button("Stamp at my feet") && objects.LocalPlayer is { } player)
            {
                StampAt(player.Position);
            }

            ImGui.SameLine();
            if (placement.IsArmedBy(this))
            {
                if (ImGui.Button("Stop placing##prefab"))
                {
                    placement.Disarm();
                }
            }
            else if (ImGui.Button("Stamp by clicking"))
            {
                placement.Arm(this, chosen?.Name ?? "prefab", StampAt);
            }

            ImGui.SameLine();
            if (ImGui.Button("Delete prefab") && chosen is not null)
            {
                store.Library.Remove(chosen.Name);
                store.Persist();
                outcome = $"Deleted {chosen.Name}.";
                chosen = null;
                if (placement.IsArmedBy(this))
                {
                    placement.Disarm();
                }
            }
        }
    }

    private static string Describe(Prefab prefab) => $"{prefab.Name} ({prefab.ItemCount} items)";

    private void StampAt(Vector3 spot)
    {
        if (chosen is null)
        {
            return;
        }

        var stamp = chosen.StampedAt(spot, Guid.NewGuid).WithoutFurnishings(model => !catalogue.Allows(model));
        var keptOut = chosen.Furnishings.Count - stamp.Furnishings.Count;
        if (stamp.ItemCount() == 0)
        {
            outcome = "Not stamped: none of its furnishings can be placed.";
            return;
        }

        if (!Editor.Apply(scene => scene.Joined(stamp)))
        {
            outcome = "Not stamped: that would be more than a stage holds.";
            return;
        }

        selection.Select(stamp.Ids());
        outcome = keptOut == 0 ? $"Stamped {chosen.Name}." : $"Stamped {chosen.Name}; {keptOut} furnishings that cannot be placed were left out.";
    }
}
