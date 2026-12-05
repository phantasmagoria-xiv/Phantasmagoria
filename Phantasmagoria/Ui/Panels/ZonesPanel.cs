using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Parts of the stage with their own environment and content, placed like anything else and set up in the inspector.
internal sealed class ZonesPanel(Workbench bench) : IStudioPanel, IPlaceableSource
{
    public string Title => "Zones";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Bullseye;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "zone";

    public IEnumerable<Placeable> Placeables => [new Placeable("Zone", bench.PlaceAZone)];

    public void Draw()
    {
        var zones = bench.Scene.Zones;
        Kit.MutedWrapped($"An area with its own look and furnishings. {zones.Count} of {bench.Room.Zones} used.");
        var whyNot = bench.WhyNoZone;
        if (Kit.IconTextButton(FontAwesomeIcon.StreetView, "Add at my feet", null, whyNot))
        {
            bench.AddZoneAtMyFeet();
        }

        Kit.NextInRow(Kit.IconTextButtonWidth(FontAwesomeIcon.MousePointer, "Place in the world"));
        if (Kit.IconTextButton(FontAwesomeIcon.MousePointer, "Place in the world"
, null, whyNot))
        {
            bench.PlaceAZone();
        }

        ImGui.Spacing();
        if (zones.IsEmpty)
        {
            Kit.EmptyState(FontAwesomeIcon.Bullseye, "No zones yet", "Add one, then set it up in the inspector.");
            return;
        }

        Kit.Heading("In this scene");
        var facts = bench.Facts;
        var chosen = bench.Selection.All.ToHashSet();
        var buttons = Kit.IconButtonWidth * 2f + ImGui.GetStyle().ItemSpacing.X * 2f;
        foreach (var zone in zones)
        {
            using var id = ImRaii.PushId(zone.Id.ToString());
            var content = bench.Scene.ContentOf(zone.Id).Count;
            var label = content == 0 ? bench.LabelOf(zone.Id) : $"{bench.LabelOf(zone.Id)} ({content})";
            if (ImGui.Selectable(label, bench.Selection.All.Contains(zone.Id), ImGuiSelectableFlags.None, new Vector2(MathF.Max(ImGui.GetContentRegionAvail().X - buttons, Kit.Scaled(60f)), 0f)))
            {
                bench.Selection.Selected = zone.Id;
            }

            ImGui.SameLine();
            var shownHere = bench.IsShownWhileEditing(zone.Id);
            if (Kit.IconButton(shownHere ? FontAwesomeIcon.Eye : FontAwesomeIcon.EyeSlash, shownHere ? "Stop showing while editing" : "Show while editing", lit: shownHere, bare: !shownHere))
            {
                bench.ShowWhileEditing(zone.Id, !shownHere);
            }

            ImGui.SameLine();
            var whyNotHere = !facts.CanBeZoned ? "Select furnishings, lights or effects." : facts.SharedZone == zone.Id ? "Already in it." : bench.WhyNoEditing();
            if (Kit.IconButton(FontAwesomeIcon.SignInAlt, "Put the selection in it", whyNotHere))
            {
                bench.PutInZone(chosen, zone.Id);
            }
        }

        ImGui.Spacing();
        var allOfThem = zones.Count == 1 ? "Remove the 1 zone in this scene? Its content stays." : $"Remove all {zones.Count} zones in this scene? Their content stays.";
        if (Confirm.Button("Remove all zones", allOfThem, "Remove them", whyNot: bench.WhyNoEditing()))
        {
            bench.Apply(scene => (scene with { Zones = [] }).Rehomed());
        }
    }
}
