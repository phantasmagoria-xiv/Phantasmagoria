using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Net;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Arrangements saved from a selection, to stamp down again anywhere.
internal sealed class PrefabBrowser(Workbench bench, FurnishingCatalogue catalogue, PrefabStore store, LanternLink lantern) : IStudioPanel, IPlaceableSource
{
    private const int NameBytes = GroupName.Longest * 4;

    private readonly WorkshopLayoutBrowser workshop = new(lantern, WorkshopLayouts.Prefab);
    private readonly WorkshopLayoutSharer sharer = new(lantern, WorkshopLayouts.Prefab);

    private string name = string.Empty;
    private Prefab? chosen;

    public string Title => "Prefabs";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Cubes;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "prefab";

    public IEnumerable<Placeable> Placeables => store.Library.Prefabs.Select(prefab => new Placeable(prefab.Name, () => Choose(prefab)));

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
        ImGui.Spacing();
        if (ImGui.CollapsingHeader("From the workshop"))
        {
            workshop.Draw("Add to my prefabs", TakeFromTheWorkshop);
        }

        if (ImGui.CollapsingHeader("Share in the workshop"))
        {
            sharer.Draw(chosen?.Name ?? string.Empty, chosen is null ? null : WorkshopLayouts.ShareableOf(chosen), chosen is null ? "Choose a prefab first." : null);
        }
    }

    // A prefab from the workshop joins this library under its own name, unless one of yours already has it.
    private void TakeFromTheWorkshop(WorkshopLayout item, byte[] document)
    {
        var taken = store.Library.Prefabs.Any(prefab => string.Equals(prefab.Name, item.Name, StringComparison.OrdinalIgnoreCase)) ? $"{item.Name} ({item.Creator})" : item.Name;
        if (WorkshopLayouts.PrefabFrom(taken, document) is not { } prefab)
        {
            bench.Say($"{item.Name} couldn't be read. It might be from a newer version of the plugin.", isBad: true);
            return;
        }

        store.Library.Save(prefab);
        store.Persist();
        bench.Say($"Added {prefab.Name} to your prefabs.");
        chosen = prefab;
    }

    private void DrawLibrary()
    {
        if (store.Library.Prefabs.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Cubes, "No prefabs yet", "A prefab is a saved set of items you can place again. Select some items in the scene, type a name here and save them. Then click a prefab to pick it up and place it.");
            return;
        }

        foreach (var prefab in store.Library.Prefabs)
        {
            if (ImGui.Selectable($"{prefab.Name}##{prefab.Name}", prefab == chosen))
            {
                Choose(prefab);
            }

            var count = Counted.Of(prefab.ItemCount, "item");
            ImGui.SameLine(MathF.Max(ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize(count).X, 0f));
            Kit.Muted(count);
        }
    }

    private void Choose(Prefab prefab)
    {
        chosen = prefab;
        if (bench.WhyNoEditing() is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(BrushFor(prefab));
    }

    // The brush holds the prefab it names, whatever is chosen or saved in the panel afterwards.
    private Brush BrushFor(Prefab prefab) => new(
        this,
        prefab.Name,
        (spot, headingDegrees) => Stamp(prefab, spot, headingDegrees),
        scene => SceneBudget.WhyNoRoomFor(scene, prefab.Furnishings.Count, prefab.Lights.Count, prefab.Effects.Count)) { Drafts = Drafted.Lift };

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
        if (Kit.Button("Save", $"Saves the {Counted.Of(ids.Count, "selected item")} as a prefab. If a prefab already has that name, it gets replaced.", whyNot)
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
        if (Kit.Button("Add at my feet", whyNot: whyNotStamp) && chosen is not null && bench.PlayerPosition is { } feet)
        {
            bench.Drafting(this, () => Stamp(chosen, feet, 0f));
        }

        ImGui.SameLine();
        if (bench.Placement.IsArmedBy(this))
        {
            if (Kit.Button("Stop placing", "Right-clicking in the world or pressing Esc stops it too."))
            {
                bench.StopPlacing();
            }
        }
        else if (Kit.Button("Place in the world", null, whyNotStamp) && chosen is not null)
        {
            bench.StartPlacing(BrushFor(chosen));
        }

        if (Confirm.Button("Delete prefab", $"Delete the prefab {chosen?.Name} for good? Placed copies stay.", "Delete it", whyNot: chosen is null ? "Choose a prefab first." : null)
            && chosen is not null)
        {
            store.Library.Remove(chosen.Name);
            store.Persist();
            bench.Say($"Deleted {chosen.Name}.");
            chosen = null;
            bench.ForgetBrushOf(this);
        }
    }

    private void Stamp(Prefab prefab, Vector3 spot, float headingDegrees)
    {
        var stamp = prefab.StampedAt(spot, Guid.NewGuid).WithoutFurnishings(model => !catalogue.Allows(model));
        if (headingDegrees != 0f)
        {
            stamp = stamp.Turned(stamp.Ids(), spot, new Orientation(headingDegrees, 0f, 0f).ToQuaternion());
        }

        var keptOut = prefab.Furnishings.Count - stamp.Furnishings.Count;
        if (stamp.ItemCount() == 0)
        {
            bench.Say("Not placed: none of its furnishings are allowed.", isBad: true);
            return;
        }

        if (!bench.Apply(scene => scene.Joined(stamp)))
        {
            return;
        }

        bench.Selection.Select(stamp.Ids());
        bench.Say(keptOut == 0 ? $"Placed {prefab.Name}." : $"Placed {prefab.Name}, minus {Counted.Of(keptOut, "disallowed furnishing")}.");
    }
}
