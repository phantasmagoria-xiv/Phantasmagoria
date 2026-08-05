using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

internal enum ShelfGroup
{
    SetDressing,
    FromYourGroup,
    Lighting,
    Atmosphere,
    Saved,
}

// One panel on the library's rail. Its group says where it is listed, so a new one goes in with its kind rather than at the end.
internal sealed record LibraryShelf(IStudioPanel Panel, ShelfGroup Group, Func<Scene, int>? InTheScene = null);

// Everything that can be placed, in one panel: the asset panels on a rail grouped by what a host is doing,
// with what was picked up lately, what was starred, and a search across all of them.
internal sealed class LibraryPanel : IStudioPanel, IHoldsPanels
{
    private const int MostFoundPerShelf = 30;
    private const float RailWidth = 150f;
    private const float LeastWidthForNames = 420f;
    private const float IconColumn = 20f;

    private readonly Workbench bench;
    private readonly LibraryMarkStore marks;
    private readonly LibraryShelf[] shelves;
    private readonly Dictionary<LibraryMark, Placeable?> resolved = [];
    private View view;
    private LibraryShelf shown;
    private string query = string.Empty;
    private string? searched;
    private (LibraryShelf Shelf, Placeable[] Entries, int Total)[] found = [];
    private Brush? noticedBrush;

    public LibraryPanel(Workbench bench, LibraryMarkStore marks, IEnumerable<LibraryShelf> shelves)
    {
        this.bench = bench;
        this.marks = marks;
        this.shelves = [.. shelves.OrderBy(shelf => shelf.Group)];
        shown = this.shelves[0];
    }

    private enum View
    {
        Shelf,
        Recent,
        Favourites,
    }

    public PanelHost? Host { get; set; }

    public string Title => Workspaces.Library;

    public FontAwesomeIcon Icon => FontAwesomeIcon.BookOpen;

    public PanelHome Home => PanelHome.Below;

    private bool Searching => query.Trim().Length > 0;

    public bool Holds(IStudioPanel panel) => shelves.Any(shelf => shelf.Panel == panel);

    public void Show(IStudioPanel panel)
    {
        if (shelves.FirstOrDefault(shelf => shelf.Panel == panel) is { } shelf)
        {
            Open(shelf);
        }
    }

    public void Draw()
    {
        NoticePlacing();
        var withNames = ImGui.GetContentRegionAvail().X >= Kit.Scaled(LeastWidthForNames);
        var railWidth = withNames ? Kit.Scaled(RailWidth) : Kit.IconButtonWidth + ImGui.GetStyle().WindowPadding.X * 2f;
        using (var rail = ImRaii.Child("rail", new Vector2(railWidth, 0f), true))
        {
            if (rail)
            {
                DrawRail(withNames);
            }
        }

        ImGui.SameLine();
        using var contents = ImRaii.Child("shelf", Vector2.Zero, false);
        if (contents)
        {
            DrawContents();
        }
    }

    private static string NameOf(ShelfGroup group) => group switch
    {
        ShelfGroup.SetDressing => "Set dressing",
        ShelfGroup.FromYourGroup => "From your group",
        ShelfGroup.Lighting => "Lighting",
        ShelfGroup.Atmosphere => "Atmosphere",
        _ => "Saved",
    };

    private void DrawRail(bool withNames)
    {
        if (withNames)
        {
            Kit.Search("##everything", "Search all", ref query, ImGui.GetContentRegionAvail().X);
        }
        else
        {
            query = string.Empty;
        }

        if (RailRow("recent", FontAwesomeIcon.History, "Recent", null, view == View.Recent && !Searching, withNames, "Whatever you've picked up to place lately, of any kind.").Chosen)
        {
            OpenMarks(View.Recent);
        }

        if (RailRow("favourites", FontAwesomeIcon.Star, "Favourites", marks.Marks.Favourites.Count, view == View.Favourites && !Searching, withNames, "Whatever you've starred, of any kind.").Chosen)
        {
            OpenMarks(View.Favourites);
        }

        ShelfGroup? group = null;
        foreach (var shelf in shelves)
        {
            if (shelf.Group != group)
            {
                group = shelf.Group;
                if (withNames)
                {
                    ImGui.Spacing();
                    Kit.Heading(NameOf(shelf.Group));
                }
                else
                {
                    ImGui.Separator();
                }
            }

            var isOn = view == View.Shelf && shelf == shown && !Searching;
            var (chosen, floatIt) = RailRow(shelf.Panel.Title, shelf.Panel.Icon, shelf.Panel.Title, shelf.InTheScene?.Invoke(bench.Scene), isOn, withNames, $"{shelf.Panel.Title}\nRight-click to pop out.");
            if (chosen)
            {
                Open(shelf);
                (shelf.Panel as IHearsItsTab)?.TabWasClicked();
            }
            else if (floatIt)
            {
                Host?.Float(shelf.Panel);
            }
        }
    }

    private static (bool Chosen, bool FloatIt) RailRow(string id, FontAwesomeIcon icon, string name, int? count, bool isOn, bool withNames, string tip)
    {
        var height = ImGui.GetFrameHeight();
        var width = ImGui.GetContentRegionAvail().X;
        var corner = ImGui.GetCursorScreenPos();
        var chosen = ImGui.Selectable($"##{id}", isOn, ImGuiSelectableFlags.None, new Vector2(0f, height));
        var floatIt = ImGui.IsItemClicked(ImGuiMouseButton.Right);
        Kit.Tip(tip);

        var canvas = ImGui.GetWindowDrawList();
        var textTop = corner.Y + (height - ImGui.GetFontSize()) / 2f;
        var iconLeft = withNames ? corner.X + Kit.Scaled(2f) : corner.X + (width - Kit.IconWidth(icon)) / 2f;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            canvas.AddText(new Vector2(iconLeft, textTop), Palette.Packed(isOn ? Palette.Accent : Palette.Muted), icon.ToIconString());
        }

        if (withNames)
        {
            var counted = count is > 0 ? $"{count}" : string.Empty;
            var countWidth = ImGui.CalcTextSize(counted).X;
            var nameLeft = corner.X + Kit.Scaled(IconColumn);
            canvas.AddText(new Vector2(nameLeft, textTop), Palette.Packed(Palette.Text), Kit.Fitted(name, width - Kit.Scaled(IconColumn) - countWidth - ImGui.GetStyle().ItemSpacing.X));
            canvas.AddText(new Vector2(corner.X + width - countWidth - Kit.Scaled(2f), textTop), Palette.Packed(Palette.Muted), counted);
        }

        return (chosen, floatIt);
    }

    private void DrawContents()
    {
        if (Searching)
        {
            DrawFound();
            return;
        }

        switch (view)
        {
            case View.Recent:
                DrawMarks(marks.Marks.Recent, FontAwesomeIcon.History, "Nothing picked up yet", "Whatever you pick up to place shows up here, newest first, whichever panel it came from.");
                break;
            case View.Favourites:
                DrawMarks(marks.Marks.Favourites, FontAwesomeIcon.Star, "No favourites yet", "Star an entry to keep it here.");
                break;
            default:
                DrawShelf(shown);
                break;
        }
    }

    private void DrawShelf(LibraryShelf shelf)
    {
        if (Host is not { } host)
        {
            return;
        }

        if (!host.IsFloating(shelf.Panel))
        {
            host.Draw(shelf.Panel);
            return;
        }

        Kit.EmptyState(FontAwesomeIcon.WindowRestore, $"{shelf.Panel.Title} is in its own window", "Close that window, or use the button below, to bring it back here.");
        if (Kit.Button($"Put {shelf.Panel.Title} back here"))
        {
            host.Dock(shelf.Panel);
        }
    }

    private void DrawFound()
    {
        Search();
        if (found.Length == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Search, "Nothing matches", "Try fewer letters. This searches every panel that can place things, by name.");
            return;
        }

        using var list = ImRaii.Child("found", Vector2.Zero, true);
        if (!list)
        {
            return;
        }

        foreach (var (shelf, entries, total) in found)
        {
            using var id = ImRaii.PushId(shelf.Panel.Title);
            ImGui.AlignTextToFramePadding();
            Kit.Icon(shelf.Panel.Icon);
            ImGui.SameLine();
            Kit.Heading(shelf.Panel.Title);
            ImGui.SameLine();
            Kit.Muted(total > entries.Length ? $"{entries.Length} of {total}" : $"{total}");
            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - Kit.ButtonWidth("Open")));
            if (Kit.Button("Open"))
            {
                Open(shelf);
            }

            for (var index = 0; index < entries.Length; index++)
            {
                DrawEntry(index, shelf, entries[index], entries[index].Name, withShelf: false);
            }
        }
    }

    private void Search()
    {
        var words = query.Trim();
        if (words == searched)
        {
            return;
        }

        searched = words;
        found = [.. shelves
            .Select(shelf => (Shelf: shelf, All: (shelf.Panel as IPlaceableSource)?.Placeables.Where(entry => entry.Name.Contains(words, StringComparison.OrdinalIgnoreCase)).ToArray() ?? []))
            .Where(each => each.All.Length > 0)
            .Select(each => (each.Shelf, each.All.Take(MostFoundPerShelf).ToArray(), each.All.Length))];
    }

    private void DrawMarks(IReadOnlyList<LibraryMark> list, FontAwesomeIcon icon, string emptyTitle, string whatToDo)
    {
        if (list.Count == 0)
        {
            Kit.EmptyState(icon, emptyTitle, whatToDo);
            return;
        }

        using var child = ImRaii.Child("marks", Vector2.Zero, true);
        if (!child)
        {
            return;
        }

        for (var index = 0; index < list.Count; index++)
        {
            var mark = list[index];
            if (shelves.FirstOrDefault(shelf => shelf.Panel.Title == mark.Shelf) is { } shelf)
            {
                DrawEntry(index, shelf, Resolve(shelf, mark), mark.Name, withShelf: true);
            }
        }
    }

    private void DrawEntry(int index, LibraryShelf shelf, Placeable? entry, string name, bool withShelf)
    {
        using var id = ImRaii.PushId(index);
        var height = ImGui.GetFrameHeight();
        var width = ImGui.GetContentRegionAvail().X - Kit.IconButtonWidth - ImGui.GetStyle().ItemSpacing.X;
        var corner = ImGui.GetCursorScreenPos();
        using (ImRaii.Disabled(entry is null))
        {
            if (ImGui.Selectable("##entry", false, ImGuiSelectableFlags.None, new Vector2(width, height)))
            {
                entry?.Arm();
            }
        }

        Kit.Tip(entry is null ? "Not available here. It might belong to another group, or it's still loading." : "Click to pick it up, then click in the world to place it.");
        var canvas = ImGui.GetWindowDrawList();
        var textTop = corner.Y + (height - ImGui.GetFontSize()) / 2f;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            canvas.AddText(new Vector2(corner.X + Kit.Scaled(2f), textTop), Palette.Packed(Palette.Muted), shelf.Panel.Icon.ToIconString());
        }

        var from = withShelf ? shelf.Panel.Title : string.Empty;
        var fromWidth = ImGui.CalcTextSize(from).X;
        var nameLeft = corner.X + Kit.Scaled(IconColumn + 4f);
        var ink = entry is null ? Palette.Muted : Palette.Text;
        canvas.AddText(new Vector2(nameLeft, textTop), Palette.Packed(ink), Kit.Fitted(name, corner.X + width - nameLeft - fromWidth - ImGui.GetStyle().ItemSpacing.X));
        canvas.AddText(new Vector2(corner.X + width - fromWidth - Kit.Scaled(4f), textTop), Palette.Packed(Palette.Muted), from);

        ImGui.SameLine();
        var mark = new LibraryMark(shelf.Panel.Title, name);
        var isFavourite = marks.IsFavourite(mark);
        if (Kit.IconButton(FontAwesomeIcon.Star, isFavourite ? "Remove from favourites" : "Add to favourites", colour: isFavourite ? Palette.Caution : Palette.Faded(Palette.Muted, 0.5f), bare: true))
        {
            marks.ToggleFavourite(mark);
        }
    }

    private Placeable? Resolve(LibraryShelf shelf, LibraryMark mark)
    {
        if (!resolved.TryGetValue(mark, out var entry))
        {
            entry = (shelf.Panel as IPlaceableSource)?.Placeables.FirstOrDefault(each => each.Name == mark.Name);
            resolved[mark] = entry;
        }

        return entry;
    }

    // Whatever an asset panel puts on the pointer is remembered as recent, whichever way it was chosen.
    private void NoticePlacing()
    {
        if (bench.Brush is not { } brush || ReferenceEquals(brush, noticedBrush))
        {
            return;
        }

        noticedBrush = brush;
        if (shelves.FirstOrDefault(shelf => ReferenceEquals(shelf.Panel, brush.Owner)) is not { Panel: IPlaceableSource source } shelf)
        {
            return;
        }

        var name = source.Placeables
            .Select(entry => entry.Name)
            .Where(each => brush.Label == each || brush.Label.StartsWith($"{each} ", StringComparison.Ordinal))
            .MaxBy(each => each.Length);
        if (name is not null)
        {
            marks.Placed(new LibraryMark(shelf.Panel.Title, name));
        }
    }

    private void Open(LibraryShelf shelf)
    {
        (view, shown, query) = (View.Shelf, shelf, string.Empty);
    }

    private void OpenMarks(View marked)
    {
        (view, query) = (marked, string.Empty);
        resolved.Clear();
    }
}
