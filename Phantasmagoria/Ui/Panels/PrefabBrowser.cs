using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Arrangements saved from a selection, to stamp down again anywhere.
internal sealed class PrefabBrowser(Workbench bench, FurnishingCatalogue catalogue, PrefabStore store) : IStudioPanel
{
    private const int NameBytes = GroupName.Longest * 4;

    private string name = string.Empty;
    private Prefab? chosen;

    public string Title => "Prefabs";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Cubes;

    public PanelHome Home => PanelHome.Below;

    public void Draw()
    {
        var whyNot = bench.WhyNoEditing();
        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("library", Columns.ListSize(wide), true))
        {
            if (list)
            {
                DrawLibrary();
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var options = ImRaii.Group();
        DrawSaving();
        ImGui.Spacing();
        DrawChosen(whyNot);
    }

    private void DrawLibrary()
    {
        if (store.Library.Prefabs.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Cubes, "No prefabs yet", "Select some items on the stage, give them a name here, and save them as a prefab to use again.");
            return;
        }

        foreach (var prefab in store.Library.Prefabs)
        {
            if (ImGui.Selectable($"{prefab.Name}##{prefab.Name}", prefab == chosen, ImGuiSelectableFlags.AllowDoubleClick))
            {
                chosen = prefab;
                bench.Brush = new Brush(this, prefab.Name, StampAt);
                if (bench.Placement.IsArmedBy(this) || ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
                {
                    bench.Placement.Arm(this, prefab.Name, StampAt);
                }
            }

            var count = $"{prefab.ItemCount} items";
            ImGui.SameLine(MathF.Max(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(count).X, 0f));
            Kit.Muted(count);
        }
    }

    private void DrawSaving()
    {
        Kit.Heading("Save the selection");
        var ids = bench.Selection.All;
        var groupSelected = bench.Facts.SharedGroup;
        var saveWidth = Kit.ButtonWidth("Save") + ImGui.GetStyle().ItemSpacing.X;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - saveWidth, Kit.Scaled(80f)));
        ImGui.InputTextWithHint("##prefab-name", groupSelected ?? "a short name", ref name, NameBytes);

        var label = GroupName.Clean(name) ?? groupSelected;
        var whyNot = ids.Count == 0 ? "Select items first." : label is null ? "Name it first." : null;
        ImGui.SameLine();
        if (Kit.Button("Save", $"Save the {ids.Count} selected items as a prefab. A prefab of the same name is replaced.", whyNot)
            && label is not null
            && Prefab.Of(label, bench.Scene, ids.ToHashSet()) is { } prefab)
        {
            store.Library.Save(prefab);
            store.Persist();
            chosen = prefab;
            bench.Say($"Saved {prefab.Name}.");
        }
    }

    private void DrawChosen(string? whyNot)
    {
        Kit.Heading(chosen?.Name ?? "No prefab chosen");
        var whyNotStamp = whyNot ?? (chosen is null ? "Choose a prefab first." : null);
        if (Kit.Button("Stamp at my feet", whyNot: whyNotStamp) && bench.PlayerPosition is { } feet)
        {
            StampAt(feet);
        }

        ImGui.SameLine();
        var placing = bench.Placement.IsArmedBy(this);
        if (Kit.Button(placing ? "Stop placing" : "Stamp by clicking", placing ? "Esc also stops." : "Click in the world to stamp it; keep clicking for more.", whyNotStamp) && chosen is not null)
        {
            bench.TogglePlacing(new Brush(this, chosen.Name, StampAt));
        }

        if (Confirm.Button("Delete prefab", $"The prefab {chosen?.Name} will be deleted from your library. This cannot be undone; what you stamped with it stays.", "Delete it", whyNot: chosen is null ? "Choose a prefab first." : null)
            && chosen is not null)
        {
            store.Library.Remove(chosen.Name);
            store.Persist();
            bench.Say($"Deleted {chosen.Name}.");
            chosen = null;
            if (bench.Placement.IsArmedBy(this))
            {
                bench.Placement.Disarm();
            }
        }
    }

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
            bench.Say("Not stamped: none of its furnishings can be placed.", isBad: true);
            return;
        }

        if (!bench.Apply(scene => scene.Joined(stamp)))
        {
            return;
        }

        bench.Selection.Select(stamp.Ids());
        bench.Say(keptOut == 0 ? $"Stamped {chosen.Name}." : $"Stamped {chosen.Name}; {keptOut} furnishings that cannot be placed were left out.");
    }
}
