using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Everything on the stage as a tree of folders and items. A folder is its items' group path. What is folded, hidden,
// locked, soloed or coloured here is this host's own and is never sent.
internal sealed class OutlinerPanel(Workbench bench, FurnishingCatalogue catalogue, GameIcon icons) : IStudioPanel
{
    private const string RowMenu = "row-menu";
    private const string RestMenu = "rest-menu";
    private const string TagFilterMenu = "tag-filter";
    private const string DeleteQuestion = "delete-many";
    private const string DragKind = "phantasmagoria-outline";
    private const int NameBytes = 256;
    private const int MostDeletedUnasked = 5;

    private string words = string.Empty;
    private OutlineKind? kindShown;
    private int? tagShown;
    private IReadOnlyList<OutlineRow> rows = [];
    private IReadOnlySet<string> folders = new HashSet<string>();
    private (IReadOnlyList<OutlineItem>? Items, OutlineFilter? Filter, StageOutline? Kept) rowsFor;
    private OutlineFilter filter = OutlineFilter.Nothing;
    private OutlineKey? cursor;
    private Renaming? renaming;
    private OutlineDrag? dragged;
    private (string Text, bool IsBad)? dropHint;
    private (HashSet<Guid> Ids, string? Folder)? askedToDelete;
    private bool deleteQuestionIsDue;
    private bool cursorWantsToBeSeen;
    private bool listHasFocus;
    private int foldersMade;
    private Action<int>? drawRow;

    public string Title => "Outliner";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Stream;

    public PanelHome Home => PanelHome.Left;

    private SceneSelection Selection => bench.Selection;

    private static float CaretZone => Kit.Scaled(16f);

    private static float Indent => Kit.Scaled(14f);

    private static float TagZone => Kit.Scaled(12f);

    public void Draw()
    {
        FollowTheOutline();
        DrawHeader();

        dropHint = null;
        var footerHeight = ImGui.GetFrameHeightWithSpacing();
        using (var list = ImRaii.Child("rows", new Vector2(0f, -footerHeight), false))
        {
            if (list)
            {
                listHasFocus = ImGui.IsWindowFocused();
                ListenToKeys();
                DrawRows();
                DrawTheRest();
            }
        }

        DrawFooter();
        AskBeforeDeletingMany();
        if (ImGui.GetDragDropPayload().IsNull)
        {
            dragged = null;
        }
    }

    private void FollowTheOutline()
    {
        var (items, kept) = (bench.Outline, bench.Kept);
        filter = new OutlineFilter(words, kindShown, tagShown);
        if (ReferenceEquals(rowsFor.Items, items) && rowsFor.Filter == filter && ReferenceEquals(rowsFor.Kept, kept))
        {
            return;
        }

        rowsFor = (items, filter, kept);
        folders = kept.FoldersWith(bench.Scene);
        rows = Outline.Rows(items, filter, kept.Folded, kept.EmptyFolders);
        if (renaming is { } edit && Outline.IndexOf(rows, edit.Key) < 0)
        {
            renaming = null;
        }
    }

    private void DrawHeader()
    {
        var buttons = (Kit.IconButtonWidth + ImGui.GetStyle().ItemSpacing.X) * 4f;
        Kit.Search("##filter", "Filter by name, folder or note", ref words, ImGui.GetContentRegionAvail().X - buttons);
        ImGui.SameLine();
        DrawTagFilter();

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.FolderPlus, "New folder, inside the folder you are on"))
        {
            NewFolder(FolderAtTheCursor(), null);
        }

        ImGui.SameLine();
        var allFolded = folders.Count > 0 && folders.All(bench.Kept.Folded.Contains);
        if (Kit.IconButton(
                allFolded ? FontAwesomeIcon.ExpandAlt : FontAwesomeIcon.CompressAlt,
                allFolded ? "Unfold every folder" : "Fold every folder",
                folders.Count == 0 ? "There are no folders yet." : null))
        {
            var all = folders;
            bench.Keep(kept => kept.Folding(all, !allFolded));
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.CheckDouble, Shortcuts.WithShortcut("Select everything", StudioCommand.SelectEverything), bench.Outline.Count == 0 ? "The stage is empty." : null))
        {
            bench.SelectEverything();
        }

        DrawKindChip("All", null, "Show every kind of item");
        DrawKindChip("Furnishings", OutlineKind.Furnishing, "Show only furnishings");
        DrawKindChip("Lights", OutlineKind.Light, null);
        DrawKindChip("Effects", OutlineKind.Effect, null);
    }

    private void DrawKindChip(string label, OutlineKind? kind, string tip)
    {
        if (kind is not null)
        {
            Kit.NextInRow(Kit.ButtonWidth(label));
        }

        var lit = kindShown == kind;
        using var fill = ImRaii.PushColor(ImGuiCol.Button, lit ? Palette.Faded(Palette.Accent, 0.3f) : Palette.Lifted);
        using var ink = ImRaii.PushColor(ImGuiCol.Text, lit ? Palette.Accent : Palette.Muted);
        using var round = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, ImGui.GetFrameHeight() / 2f);
        if (ImGui.Button(label))
        {
            kindShown = kind;
        }

        Kit.Tip(tip);
    }

    private void DrawTagFilter()
    {
        var colour = tagShown is { } shown && ColourTag.ColourOf(shown) is { } tint ? new Vector4(tint, 1f) : (Vector4?)null;
        var tip = tagShown switch
        {
            null => "Filter by colour tag",
            ColourTag.None => "Untagged only",
            { } tag => $"{ColourTag.NameOf(tag)} only",
        };
        if (Kit.IconButton(FontAwesomeIcon.Tag, tip, lit: tagShown is not null, colour: colour))
        {
            ImGui.OpenPopup(TagFilterMenu);
        }

        using var popup = ImRaii.Popup(TagFilterMenu);
        if (!popup)
        {
            return;
        }

        if (ImGui.MenuItem("Any tag", string.Empty, tagShown is null))
        {
            tagShown = null;
        }

        if (ImGui.MenuItem("Untagged", string.Empty, tagShown == ColourTag.None))
        {
            tagShown = ColourTag.None;
        }

        ImGui.Separator();
        foreach (var tag in ColourTag.All)
        {
            if (TagEntry(tag, tagShown == tag))
            {
                tagShown = tag;
            }
        }
    }

    private void DrawRows()
    {
        if (bench.Outline.Count == 0 && rows.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Cubes, "Nothing placed yet", "Choose a furnishing, light or effect in the browser and add it at your feet, or place it by clicking in the world.");
            return;
        }

        if (rows.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Search, "Nothing matches", "No item on this stage is of that kind, tag and name.");
            return;
        }

        var pitch = ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.Y;
        if (cursorWantsToBeSeen && cursor is { } key && Outline.IndexOf(rows, key) is >= 0 and var at)
        {
            var top = ImGui.GetCursorPosY() + at * pitch;
            if (top < ImGui.GetScrollY())
            {
                ImGui.SetScrollY(top);
            }
            else if (top + pitch > ImGui.GetScrollY() + ImGui.GetWindowHeight())
            {
                ImGui.SetScrollY(top + pitch - ImGui.GetWindowHeight());
            }

            cursorWantsToBeSeen = false;
        }

        RowClip.Draw(rows.Count, ImGui.GetFrameHeight(), drawRow ??= DrawRow);
    }

    private void DrawRow(int index)
    {
        var row = rows[index];
        using var id = row.IsGroup ? ImRaii.PushId($"folder {row.Group}") : ImRaii.PushId(row.Id.GetHashCode());

        var corner = ImGui.GetCursorScreenPos();
        var size = new Vector2(MathF.Max(ImGui.GetContentRegionAvail().X, 1f), ImGui.GetFrameHeight());
        if (renaming is { } edit && edit.Key == row.Key)
        {
            DrawRenaming(row, edit, corner, size);
            return;
        }

        var atCursor = cursor == row.Key;
        var selected = row.Members.Count > 0 ? row.Members.All(Selection.All.Contains) : atCursor;
        if (ImGui.Selectable("##row", selected, ImGuiSelectableFlags.AllowItemOverlap, size))
        {
            Clicked(row, corner);
        }

        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && !IsOnTheCaret(row, corner) && CanRename(row))
        {
            BeginRenaming(row.Key, row.Label);
        }

        if (ImGui.IsItemClicked(ImGuiMouseButton.Right))
        {
            cursor = row.Key;
            if (!selected)
            {
                Selection.Select(row.Members);
            }
        }

        if (dragged is null)
        {
            Kit.Tip(row.Note);
        }

        OfferToDrag(row);
        TakeADrop(row.Group, corner, size);
        DrawRowMenu(row);

        ImGui.SameLine();
        var allHidden = hidden == row.Members.Count;
        var what = row.IsGroup ? "this group" : "this item";
        if (Kit.IconButton(
                allHidden ? FontAwesomeIcon.EyeSlash : FontAwesomeIcon.Eye,
                allHidden ? $"Show {what} again" : $"Hide {what} for you. Guests still see it",
                colour: hidden > 0 ? Palette.Muted : Palette.Faded(Palette.Text, 0.7f),
                bare: true))
        {
            bench.HideOrShow(row.Members);
        }
    }

    private void Decorate(OutlineRow row, Vector2 corner, float width, float height, int hidden)
    {
        var canvas = ImGui.GetWindowDrawList();
        var padding = ImGui.GetStyle().FramePadding;
        var iconSide = height - Kit.Scaled(4f);
        var textTop = corner.Y + (height - ImGui.GetFontSize()) / 2f;
        var x = corner.X + padding.X + row.Depth * Kit.Scaled(16f);
        var ink = hidden == row.Members.Count ? Palette.Muted : Palette.Text;

        canvas.PushClipRect(corner, corner + new Vector2(width, height), true);
        if (row.IsGroup)
        {
            DrawIcon(canvas, folded.Contains(row.Label) && filter.Trim().Length == 0 ? FontAwesomeIcon.CaretRight : FontAwesomeIcon.CaretDown, new Vector2(x, textTop), Palette.Muted);
            x += CaretZone;
            canvas.AddText(new Vector2(x, textTop), Palette.Packed(Palette.Accent), row.Label);
            x += ImGui.CalcTextSize(row.Label).X + ImGui.GetStyle().ItemInnerSpacing.X;
            canvas.AddText(new Vector2(x, textTop), Palette.Packed(Palette.Muted), hidden == 0 ? $"{row.Members.Count}" : $"{row.Members.Count}, {hidden} hidden");
        }
        else
        {
            if (row.Model is { } model && catalogue.IconOf(model) is { } iconId)
            {
                icons.DrawAt(new Vector2(x, corner.Y + Kit.Scaled(2f)), iconId, iconSide);
            }
            else
            {
                DrawIcon(canvas, IconOf(row.Kind), new Vector2(x, textTop), TintOf(row.Kind));
            }

            canvas.AddText(new Vector2(x + iconSide + ImGui.GetStyle().ItemInnerSpacing.X, textTop), Palette.Packed(ink), row.Label);
        }

        canvas.PopClipRect();
    }

    private static float CaretZone => Kit.Scaled(18f);

    private static void DrawIcon(ImDrawListPtr canvas, FontAwesomeIcon icon, Vector2 at, Vector4 colour)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        canvas.AddText(at, Palette.Packed(colour), icon.ToIconString());
    }

    private static FontAwesomeIcon IconOf(OutlineKind kind) => kind switch
    {
        OutlineKind.Light => FontAwesomeIcon.Lightbulb,
        OutlineKind.Effect => FontAwesomeIcon.Magic,
        _ => FontAwesomeIcon.Couch,
    };

    private static Vector4 TintOf(OutlineKind kind) => kind switch
    {
        OutlineKind.Light => Palette.Caution,
        OutlineKind.Effect => Palette.Accent,
        _ => Palette.Muted,
    };

    private void Clicked(OutlineRow row, Vector2 corner)
    {
        var io = ImGui.GetIO();
        if (row.IsGroup)
        {
            if (io.MousePos.X < corner.X + ImGui.GetStyle().FramePadding.X + CaretZone)
            {
                if (!folded.Remove(row.Label))
                {
                    folded.Add(row.Label);
                }

                folds++;
            }
            else if (io.KeyCtrl)
            {
                var all = row.Members.All(Selection.All.Contains);
                Selection.Select(all ? Selection.All.Except(row.Members) : Selection.All.Union(row.Members));
            }
            else
            {
                Selection.Select(row.Members);
            }

            return;
        }

        if (io.KeyShift && Selection.Selected is { } anchor)
        {
            Selection.Select(Outline.Range(rows, anchor, row.Id).Reverse());
        }
        else if (io.KeyCtrl)
        {
            Selection.Toggle(row.Id);
        }
        else
        {
            Selection.Selected = row.Id;
        }
    }

    private void DrawRowMenu(OutlineRow row)
    {
        using var menu = ImRaii.ContextPopupItem(RowMenu);
        if (!menu)
        {
            return;
        }

        var count = Selection.All.Count;
        Kit.Muted(count == 1 ? row.Label : $"{count} items");
        ImGui.Separator();
        if (ImGui.MenuItem("Duplicate", Shortcuts.LabelOf(StudioCommand.DuplicateSelection)))
        {
            bench.DuplicateSelection();
        }

        if (ImGui.MenuItem(Selection.All.All(Selection.Hidden.Contains) ? "Show" : "Hide", Shortcuts.LabelOf(StudioCommand.HideOrShowSelection)))
        {
            bench.HideOrShowSelection();
        }

        if (ImGui.MenuItem("Move to my feet"))
        {
            bench.MoveSelectionToMyFeet();
        }

        if (row.Group is { } group)
        {
            ImGui.Separator();
            if (ImGui.MenuItem($"Select all of {group}"))
            {
                Selection.Select(bench.Scene.MembersOf(group));
            }

            if (ImGui.MenuItem("Take out of the group"))
            {
                var ids = Selection.All.ToHashSet();
                bench.Apply(scene => scene.Grouped(ids, null));
            }
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Delete", Shortcuts.LabelOf(StudioCommand.DeleteSelection)))
        {
            bench.DeleteSelection();
        }
    }

    private void DrawFooter()
    {
        var total = bench.Outline.Count;
        var chosen = Selection.All.Count;
        Kit.Muted(chosen == 0 ? $"{total} on stage" : $"{total} on stage · {chosen} selected");
        Kit.Tip("Click selects one. Ctrl-click adds or removes. Shift-click selects a range. Click a group's name to select all of it. Right-click for more.");
    }
}
