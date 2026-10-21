using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Effects;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Panels.Inspector;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// The game's effects, by where they come from, with the host's starred and lately placed ones ahead of them.
// Stars and recent picks are the library's, so an effect starred here is starred there too.
internal sealed class EffectBrowser : IStudioPanel, IPlaceableSource
{
    private const int MostShown = 400;
    private const int Favourites = 0;
    private const int Recent = 1;
    private const int FirstSource = 2;
    private const float IconColumn = 22f;
    private static readonly EffectSource[] Sources = Enum.GetValues<EffectSource>();
    private static readonly string[] OrderNames = ["Named first", "A to Z", "By kind"];
    private static readonly IEnumerable<EffectLookPreset> LooksToPlace = [EffectLookPreset.GamesOwn, .. EffectLookPreset.All];

    private readonly Workbench bench;
    private readonly EffectCatalogue catalogue;
    private readonly LibraryMarkStore marks;
    private readonly Placer placer;
    private readonly Action<int> drawRow;

    private int viewIndex = FirstSource + Array.IndexOf(Sources, EffectSource.GroundMarker);
    private string search = string.Empty;
    private string? kind;
    private int orderIndex;
    private EffectLookPreset? placingLook;
    private (int View, string Search, int Names, string? Kind, int Order, LibraryMarks Marks)? searched;
    private EffectEntry[] found = [];
    private int matching;
    private IReadOnlyList<string> kinds = [];
    private EffectEntry? chosen;
    private (int Names, Placeable[] All)? placeables;
    private (int Names, Dictionary<string, EffectEntry> ByName)? named;

    public EffectBrowser(Workbench bench, EffectCatalogue catalogue, LibraryMarkStore marks)
    {
        this.bench = bench;
        this.catalogue = catalogue;
        this.marks = marks;
        placer = new Placer(bench, this, "effects", SceneBudget.Effects, 0.5f, 6f, 1.5f, whyNoRoom: WhyNoRoom, brushFor: BrushFor);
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
        DrawFilters();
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

        ImGui.Spacing();
        DrawLookToPlace();
        placer.Draw(chosen?.Name, whyNot, AddAround, scene => scene with { Effects = [] }, bench.Scene.Effects.Count);
    }

    private static string Describe(EffectSource source) => source switch
    {
        EffectSource.GroundMarker => "Ground markers",
        EffectSource.Status => "Status effects",
        EffectSource.Zone => "From the game's zones",
        EffectSource.Common => "Common effects",
        _ => EffectLabel.Tidied(source.ToString()),
    };

    private static string KindOf(EffectSource source) => source switch
    {
        EffectSource.GroundMarker => "ground marker",
        EffectSource.Status => "status effect",
        EffectSource.Zone => "zone effect",
        _ => "effect",
    };

    private static FontAwesomeIcon IconOf(EffectSource source) => source switch
    {
        EffectSource.GroundMarker => FontAwesomeIcon.DotCircle,
        EffectSource.Status => FontAwesomeIcon.Heartbeat,
        _ => FontAwesomeIcon.Magic,
    };

    private static string? WhyNoRoom(Scene scene) => SceneBudget.WhyNoRoomFor(scene, effects: 1);

    private string ViewName(int view) => view switch
    {
        Favourites => $"Favourites ({marks.Marks.Favourites.Count(mark => mark.Shelf == Title)})",
        Recent => "Recent",
        _ => $"{Describe(Sources[view - FirstSource])} ({catalogue.CountFrom(Sources[view - FirstSource])})",
    };

    private void DrawSearch()
    {
        ImGui.SetNextItemWidth(Kit.Room(Kit.Scaled(190f)));
        using (var combo = ImRaii.Combo("##view", ViewName(viewIndex)))
        {
            if (combo)
            {
                for (var view = 0; view < FirstSource + Sources.Length; view++)
                {
                    if (view == FirstSource)
                    {
                        ImGui.Separator();
                    }

                    if (ImGui.Selectable(ViewName(view), view == viewIndex))
                    {
                        (viewIndex, kind) = (view, null);
                    }
                }
            }
        }

        Kit.Tip("Starred, recent, or a kind of game effect.");
        var count = matching > MostShown ? $"first {MostShown}" : $"{matching} found";
        var countWidth = ImGui.CalcTextSize(count).X + ImGui.GetStyle().ItemSpacing.X;
        Kit.NextInRow(Kit.Scaled(160f) + countWidth);
        Kit.Search("##search", "Search effects", ref search, ImGui.GetContentRegionAvail().X - countWidth);
        if (searched != (viewIndex, search, catalogue.Revision, kind, orderIndex, marks.Marks))
        {
            Find();
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Palette.Muted, count);
        Kit.Tip(matching > MostShown ? $"{matching} in all. Type to narrow." : null);
    }

    private void Find()
    {
        searched = (viewIndex, search, catalogue.Revision, kind, orderIndex, marks.Marks);
        var words = search.Trim();
        EffectEntry[] all = viewIndex switch
        {
            Favourites => [.. Marked(marks.Marks.Favourites).Where(entry => entry.Label.Matches(words))],
            Recent => [.. Marked(marks.Marks.Recent).Where(entry => entry.Label.Matches(words))],
            _ => [.. catalogue.Search(Sources[viewIndex - FirstSource], words, int.MaxValue)],
        };

        kinds = EffectShelf.KindsAmong(all.Select(entry => entry.Label));
        kind = kinds.Contains(kind) ? kind : null;
        var narrowed = all.Where(entry => EffectShelf.IsOfKind(entry.Label, kind)).ToArray();
        matching = narrowed.Length;
        var ordered = viewIndex == Recent ? narrowed : EffectShelf.Sorted(narrowed, entry => entry.Label, (EffectOrder)orderIndex);
        found = [.. ordered.Take(MostShown)];
        chosen = chosen is null ? null : catalogue.Current(chosen);
    }

    // The starred or recent effects, by the names they were starred under, or by their file names if starred before the effects were named.
    private IEnumerable<EffectEntry> Marked(IEnumerable<LibraryMark> list)
    {
        if (named?.Names != catalogue.Revision)
        {
            var byName = new Dictionary<string, EffectEntry>(StringComparer.Ordinal);
            var every = Sources.SelectMany(source => catalogue.Search(source, string.Empty, int.MaxValue)).ToArray();
            foreach (var entry in every)
            {
                byName.TryAdd(entry.Name, entry);
            }

            foreach (var entry in every)
            {
                byName.TryAdd(EffectLabel.Tidied(entry.Label.FileName), entry);
            }

            named = (catalogue.Revision, byName);
        }

        var known = named.Value.ByName;
        return list.Where(mark => mark.Shelf == Title).Select(mark => known.GetValueOrDefault(mark.Name)).OfType<EffectEntry>().Distinct();
    }

    private void DrawFilters()
    {
        var anyKinds = kinds.Count > 0;
        if (anyKinds)
        {
            DrawKindChip("All", null, "Every kind");
            foreach (var each in kinds)
            {
                DrawKindChip(each, each, each == EffectShelf.Unkinded ? "Effects of no known kind" : $"Only {each.ToLowerInvariant()} effects");
            }
        }

        if (viewIndex == Recent)
        {
            return;
        }

        var width = Kit.Scaled(120f);
        if (anyKinds)
        {
            Kit.NextInRow(width);
        }

        ImGui.SetNextItemWidth(Kit.Room(width));
        ImGui.Combo("##order"
, ref orderIndex, OrderNames, OrderNames.Length);
        Kit.Tip("Named first: game-named effects before bare file names.");
    }

    private void DrawKindChip(string label, string? shows, string tip)
    {
        if (shows is not null)
        {
            Kit.NextInRow(Kit.ButtonWidth(label));
        }

        var lit = kind == shows;
        using var fill = ImRaii.PushColor(ImGuiCol.Button, lit ? Palette.Faded(Palette.Accent, 0.3f) : Palette.Lifted);
        using var ink = ImRaii.PushColor(ImGuiCol.Text, lit ? Palette.Accent : Palette.Muted);
        using var round = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, ImGui.GetFrameHeight() / 2f);
        if (ImGui.Button(label))
        {
            kind = shows;
        }

        Kit.Tip(tip);
    }

    private void DrawCatalogue()
    {
        if (found.Length > 0)
        {
            RowClip.Draw(found.Length, ImGui.GetFrameHeight(), drawRow);
            return;
        }

        var searching = search.Trim().Length > 0 || kind is not null;
        switch (viewIndex)
        {
            case Favourites when !searching:
                Kit.EmptyState(FontAwesomeIcon.Star, "No favourites yet", "Star an effect to keep it here.");
                break;
            case Recent when !searching:
                Kit.EmptyState(FontAwesomeIcon.History, "Nothing picked up yet", "Effects you pick up show here.");
                break;
            default:
                Kit.EmptyState(FontAwesomeIcon.Search, "Nothing matches", "Try fewer letters or another list.");
                break;
        }
    }

    private void DrawRow(int index)
    {
        var entry = found[index];
        using var id = ImRaii.PushId(index);
        var height = ImGui.GetFrameHeight();
        var width = ImGui.GetContentRegionAvail().X - Kit.IconButtonWidth - ImGui.GetStyle().ItemSpacing.X;
        var corner = ImGui.GetCursorScreenPos();
        if (ImGui.Selectable("##entry", entry == chosen, ImGuiSelectableFlags.AllowItemOverlap, new Vector2(width, height)))
        {
            Choose(entry);
        }

        Kit.Tip(entry.Label.Details);
        var canvas = ImGui.GetWindowDrawList();
        var textTop = corner.Y + (height - ImGui.GetFontSize()) / 2f;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            canvas.AddText(new Vector2(corner.X + Kit.Scaled(3f), textTop), Palette.Packed(Palette.Accent), IconOf(entry.Source).ToIconString());
        }

        // The name comes first: what kind it is gets what the name leaves, and never more than a third of the row.
        var (name, kindOf) = Parts(entry);
        var nameLeft = corner.X + Kit.Scaled(IconColumn + 4f);
        var room = corner.X + width - nameLeft - ImGui.GetStyle().ItemSpacing.X * 2f;
        var what = Kit.Fitted(kindOf, MathF.Max(room - ImGui.CalcTextSize(name).X, width / 3f));
        var whatWidth = ImGui.CalcTextSize(what).X;
        canvas.AddText(new Vector2(nameLeft, textTop), Palette.Packed(Palette.Text), Kit.Fitted(name, room - whatWidth));

        canvas.AddText(new Vector2(corner.X + width - whatWidth - Kit.Scaled(4f), textTop), Palette.Packed(Palette.Muted), what);

        ImGui.SameLine();
        var mark = new LibraryMark(Title, entry.Name);
        var isFavourite = marks.IsFavourite(mark);
        if (Kit.IconButton(FontAwesomeIcon.Star, isFavourite ? "Remove from favourites" : "Add to favourites", colour: isFavourite ? Palette.Caution : Palette.Faded(Palette.Muted, 0.5f), bare: true))
        {
            marks.ToggleFavourite(mark);
        }
    }

    // The name without the kind it starts with, which is shown at the end of the row instead.
    private static (string Name, string What) Parts(EffectEntry entry)
    {
        var label = entry.Label;
        if (label.Kind is not { } known)
        {
            return (label.DisplayName, KindOf(entry.Source));
        }

        var lead = known + EffectLabel.Separator;
        return (label.DisplayName.StartsWith(lead, StringComparison.Ordinal) ? label.DisplayName[lead.Length..] : label.DisplayName, known);
    }

    // The look effects are placed with. The inspector shows the same choice while one is on the pointer.
    private void DrawLookToPlace()
    {
        Kit.Muted(placingLook is { } look ? $"Place with look: {look.Name}" : "Place with the game's look");
        Kit.Tip("Applies to effects you place next.");
        if (EffectEditor.Presets(LooksToPlace, placingLook ?? EffectLookPreset.GamesOwn) is { } picked)
        {
            placingLook = picked == EffectLookPreset.GamesOwn ? null : picked;
        }
    }

    private Brush BrushFor(string label) => new(this, label, AddAround, WhyNoRoom) { Drafts = Drafted.NameAndLift, Settings = DrawLookToPlace, SettingsTitle = "Look" };

    private void Choose(EffectEntry entry)
    {
        chosen = entry;
        if (bench.WhyNoEditing(CapabilityId.Effect) is { } whyNot)
        {
            bench.Say(whyNot, isBad: true);
            return;
        }

        marks.Placed(new LibraryMark(Title, entry.Name));
        bench.StartPlacing(BrushFor(entry.Name));
    }

    private void AddAround(Vector3 centre, float headingDegrees)
    {
        if (chosen is null)
        {
            return;
        }

        var look = placingLook?.On(EffectLook.Plain) ?? EffectLook.Plain;
        var added = GridFormation.Around(centre, placer.Count, placer.Spacing)
            .Select(spot => new SceneEffect(Guid.NewGuid(), chosen.Path, spot.Position).Looking(look))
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
