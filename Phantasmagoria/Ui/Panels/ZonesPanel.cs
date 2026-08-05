using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Parts of the stage with their own environment, placed like anything else and set up in the inspector.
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
        Kit.MutedWrapped($"A zone is a part of the stage with its own fog, sky, light or weather. Each guest sees it from where they stand, and it fades in as they walk into it. {zones.Count} of {SceneBudget.Zones} used.");
        var whyNot = bench.WhyNoZone;
        if (Kit.IconTextButton(FontAwesomeIcon.StreetView, "Add at my feet", null, whyNot))
        {
            bench.AddZoneAtMyFeet();
        }

        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.MousePointer, "Place in the world", "Click in the world to put a zone there.", whyNot))
        {
            bench.PlaceAZone();
        }

        ImGui.Spacing();
        if (zones.IsEmpty)
        {
            Kit.EmptyState(FontAwesomeIcon.Bullseye, "No zones yet", "Add one, then choose its shape and what changes inside it in the inspector.");
            return;
        }

        Kit.Heading("In this scene");
        foreach (var zone in zones)
        {
            using var id = ImRaii.PushId(zone.Id.ToString());
            if (ImGui.Selectable(bench.LabelOf(zone.Id), bench.Selection.All.Contains(zone.Id)))
            {
                bench.Selection.Selected = zone.Id;
            }

            Kit.Tip("Select it, to set it up in the inspector.");
        }

        ImGui.Spacing();
        var allOfThem = zones.Count == 1 ? "Remove the 1 zone in this scene?" : $"Remove all {zones.Count} zones in this scene?";
        if (Confirm.Button("Remove all zones", allOfThem, "Remove them", whyNot: bench.WhyNoEditing()))
        {
            bench.Apply(scene => scene with { Zones = [] });
        }
    }
}
