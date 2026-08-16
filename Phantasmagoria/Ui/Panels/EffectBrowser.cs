using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

internal sealed class EffectBrowser : IStudioPanel, IPlaceableSource
{
    private const int MostShown = 400;
    private static readonly EffectSource[] Sources = Enum.GetValues<EffectSource>();

    private readonly Workbench bench;
    private readonly EffectCatalogue catalogue;
    private readonly Placer placer;
    private readonly string[] sourceLabels;
    private readonly Action<int> drawRow;

    private int sourceIndex = Array.IndexOf(Sources, EffectSource.GroundMarker);
    private string search = string.Empty;
    private (int Source, string Search, int Names)? searched;
    private EffectEntry[] found = [];
    private EffectEntry? chosen;
    private (int Names, Placeable[] All)? placeables;

    public EffectBrowser(Workbench bench, EffectCatalogue catalogue)
    {
        this.bench = bench;
        this.catalogue = catalogue;
        placer = new Placer(bench, this, "effects", SceneBudget.Effects, 0.5f, 6f, 1.5f, whyNoRoom: WhyNoRoom, brushFor: label => new Brush(this, label, AddAround, WhyNoRoom) { Drafts = Drafted.NameAndLift });
        sourceLabels = [.. Sources.Select(source => $"{Describe(source)} ({catalogue.CountFrom(source)})")];
        drawRow = DrawRow;
    }

    public string Title => "Effects";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Magic;

    public PanelHome Home => PanelHome.Below;

    public string Noun => "effect";

    // Every source, kept until the effects are named again: a few thousand, which the command box ranks as one types.
    public IEnumerable<Placeable> Placeables
    {
        get
        {
            if (placeables?.Names != catalogue.Revision)
            {
                placeables = (catalogue.Revision, [.. Sources.SelectMany(source => catalogue.Search(source, string.Empty, int.MaxValue).Select(entry => new Placeable(entry.Name, () => Choose(entry), KindOf(source))))]);
            }

            return placeables.Value.All;
        }
    }

    public void Draw()
    {
        var whyNot = bench.WhyNoEditing(CapabilityId.Effect);
        if (whyNot is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, whyNot, Palette.Caution);
        }

        DrawSearch();
        var wide = Columns.IsWide;
        using (var list = ImRaii.Child("catalogue", Columns.ListSize(wide), true))
        {
            if (list)
            {
                DrawCatalogue();
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var options = ImRaii.Group();
        if (chosen is null)
        {
            Kit.MutedWrapped("Click an effect, then click in the world.");
        }
        else
        {
            ImGui.TextWrapped(chosen.Name);
            Kit.MutedWrapped(chosen.Path);
            Kit.Tip(chosen.Label.Details);
        }

        placer.Draw(chosen?.Name, whyNot, AddAround, scene => scene with { Effects = [] }, bench.Scene.Effects.Count);
    }

    private static string Describe(EffectSource source) => source switch
    {
        EffectSource.GroundMarker => "Ground markers",
        EffectSource.Status => "Status effects",
        _ => "Common effects",
    };

    private static string KindOf(EffectSource source) => source switch
    {
        EffectSource.GroundMarker => "ground marker",
        EffectSource.Status => "status effect",
        _ => "effect",
    };

    private void DrawSearch()
    {
        ImGui.SetNextItemWidth(Kit.Scaled(190f));
        ImGui.Combo("##source", ref sourceIndex, sourceLabels, sourceLabels.Length);
        Kit.Tip("The kind of game effect to list.");
        ImGui.SameLine();
        Kit.Search("##search", "Search by name, ability or file", ref search, ImGui.GetContentRegionAvail().X - Kit.Scaled(130f));
        if (searched != (sourceIndex, search, catalogue.Revision))
        {
            searched = (sourceIndex, search, catalogue.Revision);
            found = [.. catalogue.Search(Sources[sourceIndex], search.Trim(), MostShown)];
            chosen = chosen is null ? null : catalogue.Current(chosen);
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Kit.Muted(found.Length == MostShown ? $"first {MostShown}" : $"{found.Length} found");
        Kit.Tip(found.Length == MostShown ? "There are more. Type part of a name to narrow it down." : null);
    }

    private void DrawCatalogue()
    {
        if (found.Length == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Search, "Nothing matches", "Try fewer letters, or a different kind of effect.");
            return;
        }

        RowClip.Draw(found.Length, ImGui.GetTextLineHeight(), drawRow);
    }

    private void DrawRow(int index)
    {
        var entry = found[index];
        using var id = ImRaii.PushId(index);
        if (ImGui.Selectable(entry.Name, entry == chosen))
        {
            Choose(entry);
        }

        if (ImGui.IsItemHovered())
        {
            Kit.Tip(entry.Label.Details);
        }
    }

    private void Choose(EffectEntry entry)
    {
        chosen = entry;
        if (bench.WhyNoEditing(CapabilityId.Effect) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        bench.StartPlacing(new Brush(this, entry.Name, AddAround, WhyNoRoom) { Drafts = Drafted.NameAndLift });
    }

    private static string? WhyNoRoom(Scene scene) => SceneBudget.WhyNoRoomFor(scene, effects: 1);

    private void AddAround(Vector3 centre, float headingDegrees)
    {
        if (chosen is null)
        {
            return;
        }

        var added = GridFormation.Around(centre, placer.Count, placer.Spacing)
            .Select(spot => new SceneEffect(Guid.NewGuid(), chosen.Path, spot.Position))
            .ToArray();
        if (bench.Apply(scene => scene with { Effects = scene.Effects.AddRange(added) }))
        {
            bench.Selection.Selected = added[^1].Id;
        }
        else
        {
            bench.Say($"Not added: a scene holds at most {SceneBudget.Effects} effects.", isBad: true);
        }
    }
}
