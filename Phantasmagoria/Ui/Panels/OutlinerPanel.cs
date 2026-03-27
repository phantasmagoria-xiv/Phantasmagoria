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

        var labelEnd = DrawToggles(row, corner, size);
        Decorate(row, corner, size, labelEnd, withLabel: true);
        if (atCursor && listHasFocus)
        {
            ImGui.GetWindowDrawList().AddRectFilled(corner, corner + new Vector2(Kit.Scaled(2f), size.Y), Palette.Packed(Palette.Accent));
        }
    }

    private void Clicked(OutlineRow row, Vector2 corner)
    {
        var io = ImGui.GetIO();
        cursor = row.Key;
        if (row.IsGroup)
        {
            if (IsOnTheCaret(row, corner))
            {
                Fold(row.Group!, !row.IsFolded);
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

    private static bool IsOnTheCaret(OutlineRow row, Vector2 corner)
    {
        var left = corner.X + ImGui.GetStyle().FramePadding.X + row.Depth * Indent;
        return row.IsGroup && ImGui.GetIO().MousePos.X >= left && ImGui.GetIO().MousePos.X < left + CaretZone;
    }

    private void Fold(string folder, bool folded) => bench.Keep(kept => kept.Folding([folder], folded));

    // The eye, the lock and the solo of a line. They are buttons while the pointer is on the line. Otherwise only
    // the ones that are on are drawn, so a stage where nothing is hidden or locked stays quiet.
    private float DrawToggles(OutlineRow row, Vector2 corner, Vector2 size)
    {
        var right = corner.X + size.X;
        if (row.Members.Count == 0)
        {
            return right;
        }

        var kept = bench.Kept;
        var hidden = kept.Hidden.IsEmpty ? 0 : row.Members.Count(kept.Hidden.Contains);
        var locked = kept.Locked.IsEmpty ? 0 : row.Members.Count(kept.Locked.Contains);
        var soloed = bench.Soloed.Count > 0 && row.Members.All(bench.Soloed.Contains);
        var pointerIsHere = dragged is null && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(corner, corner + size);
        if (!pointerIsHere && hidden == 0 && locked == 0 && !soloed)
        {
            return right;
        }

        var slot = Kit.IconButtonWidth;
        var left = right - slot * 3f;
        var (allHidden, allLocked) = (hidden == row.Members.Count, locked == row.Members.Count);
        var what = row.IsGroup ? "this folder" : "this item";
        if (!pointerIsHere)
        {
            var canvas = ImGui.GetWindowDrawList();
            var top = corner.Y + (size.Y - ImGui.GetFontSize()) / 2f;
            void Mark(int place, FontAwesomeIcon icon, Vector4 colour) =>
                DrawIcon(canvas, icon, new Vector2(left + slot * place + (slot - Kit.IconWidth(icon)) / 2f, top), colour);

            if (soloed)
            {
                Mark(0, FontAwesomeIcon.Bullseye, Palette.Accent);
            }

            if (locked > 0)
            {
                Mark(1, FontAwesomeIcon.Lock, allLocked ? Palette.Caution : Palette.Faded(Palette.Caution, 0.5f));
            }

            if (hidden > 0)
            {
                Mark(2, FontAwesomeIcon.EyeSlash, allHidden ? Palette.Muted : Palette.Faded(Palette.Muted, 0.5f));
            }

            return left;
        }

        ImGui.SameLine();
        ImGui.SetCursorScreenPos(new Vector2(left, corner.Y));
        if (Kit.IconButton(
                FontAwesomeIcon.Bullseye,
                soloed ? "End solo" : $"Solo {what} for you. Guests still see everything. Ctrl adds.",
                lit: soloed,
                colour: soloed ? null : Palette.Faded(Palette.Text, 0.7f),
                bare: !soloed))
        {
            bench.SoloOrNot(row.Members, ImGui.GetIO().KeyCtrl);
        }

        ImGui.SameLine(0f, 0f);
        if (Kit.IconButton(
                allLocked ? FontAwesomeIcon.Lock : FontAwesomeIcon.LockOpen,
                allLocked ? $"Unlock {what}" : $"Lock {what} where it stands: the gizmo will not move it",
                colour: locked > 0 ? Palette.Caution : Palette.Faded(Palette.Text, 0.7f),
                bare: true))
        {
            bench.LockOrUnlock(row.Members);
        }

        ImGui.SameLine(0f, 0f);
        if (Kit.IconButton(
                allHidden ? FontAwesomeIcon.EyeSlash : FontAwesomeIcon.Eye,
                allHidden ? $"Show {what} again" : $"Hide {what} for you. Guests still see it",
                colour: hidden > 0 ? Palette.Muted : Palette.Faded(Palette.Text, 0.7f),
                bare: true))
        {
            bench.HideOrShow(row.Members);
        }

        return left;
    }

    // Draws a line's guides, fold arrow, icon and tag, and its name when asked. Gives back where the name starts.
    private float Decorate(OutlineRow row, Vector2 corner, Vector2 size, float labelEnd, bool withLabel)
    {
        var canvas = ImGui.GetWindowDrawList();
        var style = ImGui.GetStyle();
        var iconSide = size.Y - Kit.Scaled(4f);
        var textTop = corner.Y + (size.Y - ImGui.GetFontSize()) / 2f;
        var x = corner.X + style.FramePadding.X + row.Depth * Indent;
        var outOfSight = row.Members.Count > 0 && row.Members.All(Selection.Hidden.Contains);
        var ink = outOfSight ? Palette.Muted : Palette.Text;

        for (var level = 0; level < row.Depth; level++)
        {
            var guide = corner.X + style.FramePadding.X + level * Indent + CaretZone / 2f;
            canvas.AddLine(new Vector2(guide, corner.Y), new Vector2(guide, corner.Y + size.Y + style.ItemSpacing.Y), Palette.Packed(Palette.Border));
        }

        canvas.PushClipRect(corner, new Vector2(labelEnd, corner.Y + size.Y), true);
        if (row.IsGroup)
        {
            DrawIcon(canvas, row.IsFolded ? FontAwesomeIcon.CaretRight : FontAwesomeIcon.CaretDown, new Vector2(x, textTop), Palette.Muted);
            x += CaretZone;
            var tint = ColourTag.ColourOf(bench.Kept.ColourOf(row.Group!)) is { } colour ? new Vector4(colour, 1f) : Palette.Accent;
            DrawIcon(canvas, row.IsFolded ? FontAwesomeIcon.Folder : FontAwesomeIcon.FolderOpen, new Vector2(x, textTop), outOfSight ? Palette.Faded(tint, 0.5f) : tint);
            x += iconSide + style.ItemInnerSpacing.X;
            if (withLabel)
            {
                canvas.AddText(new Vector2(x, textTop), Palette.Packed(ink), row.Label);
                var after = x + ImGui.CalcTextSize(row.Label).X + style.ItemInnerSpacing.X * 2f;
                canvas.AddText(new Vector2(after, textTop), Palette.Packed(Palette.Faded(Palette.Muted, 0.8f)), $"{row.Members.Count}");
            }
        }
        else
        {
            x += CaretZone;
            if (row.Model is { } model && catalogue.IconOf(model) is { } iconId)
            {
                icons.DrawAt(new Vector2(x, corner.Y + Kit.Scaled(2f)), iconId, iconSide);
            }
            else
            {
                DrawIcon(canvas, IconOf(row.Kind), new Vector2(x, textTop), outOfSight ? Palette.Faded(TintOf(row.Kind), 0.5f) : TintOf(row.Kind));
            }

            x += iconSide + style.ItemInnerSpacing.X;
            DrawTagDot(canvas, new Vector2(x + TagZone / 2f - Kit.Scaled(2f), corner.Y + size.Y / 2f), row.Tag);
            x += TagZone;
            if (withLabel)
            {
                canvas.AddText(new Vector2(x, textTop), Palette.Packed(ink), row.Label);
                var after = x + ImGui.CalcTextSize(row.Label).X + style.ItemInnerSpacing.X * 2f;
                if (row.Note is not null)
                {
                    DrawIcon(canvas, FontAwesomeIcon.StickyNote, new Vector2(after, textTop), Palette.Faded(Palette.Caution, 0.7f));
                    after += Kit.IconWidth(FontAwesomeIcon.StickyNote) + style.ItemInnerSpacing.X * 2f;
                }

                if (row.WorkedOutLabel is { } kind)
                {
                    canvas.AddText(new Vector2(after, textTop), Palette.Packed(Palette.Faded(Palette.Muted, 0.8f)), kind);
                }
            }
        }

        canvas.PopClipRect();
        return x;
    }

    private static void DrawIcon(ImDrawListPtr canvas, FontAwesomeIcon icon, Vector2 at, Vector4 colour)
    {
        using var font = ImRaii.PushFont(UiBuilder.IconFont);
        canvas.AddText(at, Palette.Packed(colour), icon.ToIconString());
    }

    private static void DrawTagDot(ImDrawListPtr canvas, Vector2 centre, int tag)
    {
        if (ColourTag.ColourOf(tag) is { } colour)
        {
            canvas.AddCircleFilled(centre, Kit.Scaled(3.5f), Palette.Packed(new Vector4(colour, 1f)));
        }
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

    // An item's name is something hosts write for hosts, so a guest's studio offers it for folders only.
    private bool CanRename(OutlineRow row) => row.IsGroup || bench.ShowsWhatHostsWrote;

    private void BeginRenaming(OutlineKey key, string text, string? gesture = null) => renaming = new Renaming(key, text, gesture);

    private void DrawRenaming(OutlineRow row, Renaming edit, Vector2 corner, Vector2 size)
    {
        var labelStart = Decorate(row, corner, size, corner.X + size.X, withLabel: false);
        ImGui.SetCursorScreenPos(new Vector2(labelStart, corner.Y));
        ImGui.SetNextItemWidth(MathF.Max(corner.X + size.X - labelStart, Kit.Scaled(60f)));
        if (edit.WantsFocus)
        {
            ImGui.SetKeyboardFocusHere();
            edit.WantsFocus = false;
        }

        var text = edit.Text;
        ImGui.InputText("##rename", ref text, NameBytes, ImGuiInputTextFlags.AutoSelectAll);
        edit.Text = text;

        // Enter and a click elsewhere both keep the name. Escape gives the old one back.
        if (!ImGui.IsItemDeactivated())
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            renaming = null;
        }
        else
        {
            Rename(row, edit);
        }
    }

    private void Rename(OutlineRow row, Renaming edit)
    {
        if (!row.IsGroup)
        {
            // Typing the name the item would have anyway leaves it unnamed, so it keeps following what the item is.
            var (id, name) = (row.Id, ItemName.Clean(edit.Text));
            var workedOut = row.WorkedOutLabel ?? row.Label;
            renaming = null;
            bench.Apply(scene => scene.Named(id, name == workedOut ? null : name));
            return;
        }

        var folder = row.Group!;
        if (OutlineMoves.WhyNotRenamed(folders, folder, edit.Text) is { } whyNot)
        {
            edit.Refusal = whyNot;
            edit.WantsFocus = true;
            return;
        }

        renaming = null;
        if (OutlineMoves.RenamedPath(folder, edit.Text) is { } renamed && renamed != folder && MoveFolder(folder, renamed, edit.Gesture))
        {
            cursor = new OutlineKey(Guid.Empty, renamed);
        }
    }

    // One edit to undo: every group beneath the folder, and every cue that shows or hides one of them, takes the new path.
    private bool MoveFolder(string from, string to, string? gesture = null)
    {
        var before = bench.Scene;
        if (!bench.Apply(scene => scene.WithFolderMoved(from, to), gesture))
        {
            return false;
        }

        var after = bench.Scene;
        bench.Keep(kept => kept.AfterFolderMoved(from, to, before, after));
        return true;
    }

    private string? FolderAtTheCursor() =>
        cursor is { } key && Outline.IndexOf(rows, key) is >= 0 and var at ? rows[at].Group : null;

    // The new folder is renamed where it appears, and making, filling and naming it are one step to undo.
    private void NewFolder(string? parent, OutlineDrag? holding)
    {
        if (OutlineMoves.NewFolderIn(folders, parent) is not { } path)
        {
            bench.Say(OutlineMoves.TooDeep, isBad: true);
            return;
        }

        // A filter would hide a folder with nothing in it, and it is about to be named where it appears.
        (words, kindShown, tagShown) = (string.Empty, null, null);
        var gesture = $"new folder {++foldersMade}";
        if (holding is { Folder: { } inner })
        {
            var withIt = new HashSet<string>(folders, StringComparer.Ordinal) { path };
            if (OutlineMoves.WhyNotInto(bench.Scene, withIt, holding, path) is { } whyNot)
            {
                bench.Say(whyNot, isBad: true);
                return;
            }

            bench.Keep(kept => kept.WithFolder(path));
            MoveFolder(inner, OutlineMoves.LandingOf(withIt, inner, path), gesture);
        }
        else if (holding is { Items.Count: > 0 })
        {
            var ids = holding.Items.ToHashSet();
            if (!bench.ApplyKeepingFolders(scene => scene.Grouped(ids, path), gesture))
            {
                return;
            }
        }
        else
        {
            bench.Keep(kept => kept.WithFolder(path));
        }

        bench.Keep(kept => kept.Folding(GroupPath.Lineage(path), false));
        cursor = new OutlineKey(Guid.Empty, path);
        cursorWantsToBeSeen = true;
        BeginRenaming(cursor.Value, GroupPath.LeafOf(path), gesture);
    }

    private void OfferToDrag(OutlineRow row)
    {
        if (!ImGui.BeginDragDropSource())
        {
            return;
        }

        ReadOnlySpan<byte> nothing = [0];
        ImGui.SetDragDropPayload(DragKind, nothing);
        dragged ??= row.IsGroup ? new OutlineDrag(row.Members, row.Group)
            : Selection.All.Contains(row.Id) ? new OutlineDrag([.. Selection.All])
            : new OutlineDrag([row.Id]);
        ImGui.TextUnformatted(dragged.Folder is { } folder ? GroupPath.LeafOf(folder)
            : dragged.Items.Count == 1 ? bench.LabelOf(dragged.Items.First())
            : $"{dragged.Items.Count} items");
        ImGui.EndDragDropSource();
    }

    // A line takes a drop for its folder: a folder's line for itself, an item's line for the folder the item is in.
    private void TakeADrop(string? target, Vector2 corner, Vector2 size)
    {
        if (dragged is not { } drag || !ImGui.BeginDragDropTarget())
        {
            return;
        }

        var whyNot = OutlineMoves.WhyNotInto(bench.Scene, folders, drag, target);
        if (whyNot is not null)
        {
            dropHint = whyNot == OutlineMoves.AlreadyThere ? null : (whyNot, true);
        }
        else if (ImGui.AcceptDragDropPayload(DragKind, ImGuiDragDropFlags.AcceptBeforeDelivery | ImGuiDragDropFlags.AcceptNoDrawDefaultRect) is { IsNull: false } payload)
        {
            var canvas = ImGui.GetWindowDrawList();
            canvas.AddRectFilled(corner, corner + size, Palette.Packed(Palette.Faded(Palette.Accent, 0.18f)), Kit.Scaled(3f));
            canvas.AddRect(corner, corner + size, Palette.Packed(Palette.Accent), Kit.Scaled(3f));
            dropHint = (target is null ? "Move to the top level" : $"Move into {target}", false);
            if (payload.IsDelivery())
            {
                Drop(drag, target);
            }
        }

        ImGui.EndDragDropTarget();
    }

    private void Drop(OutlineDrag drag, string? target)
    {
        var all = folders;
        if (drag.Folder is { } folder)
        {
            var landing = OutlineMoves.LandingOf(all, folder, target);
            if (OutlineMoves.WhyNotInto(bench.Scene, all, drag, target) is null && MoveFolder(folder, landing))
            {
                cursor = new OutlineKey(Guid.Empty, landing);
            }
        }
        else
        {
            bench.ApplyKeepingFolders(scene => scene.MovedInto(all, drag, target));
        }

        if (target is not null)
        {
            bench.Keep(kept => kept.Folding(GroupPath.Lineage(target), false));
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
        var holding = row.IsGroup ? new OutlineDrag(row.Members, row.Group) : new OutlineDrag([.. Selection.All]);
        var besideTheRow = row.IsGroup ? GroupPath.ParentOf(row.Group!) : row.Group;
        Kit.Muted(row.IsGroup ? $"{row.Group} · {row.Members.Count}" : count == 1 ? row.Label : $"{count} items");
        ImGui.Separator();
        if (ImGui.MenuItem("Rename", "F2", false, CanRename(row)))
        {
            BeginRenaming(row.Key, row.Label);
        }

        if (ImGui.MenuItem(row.IsGroup ? "New folder around this one" : "New folder from selection", string.Empty, false, row.IsGroup || count > 0))
        {
            NewFolder(besideTheRow, holding);
        }

        if (ImGui.MenuItem(row.IsGroup ? "New empty folder inside" : "New empty folder"))
        {
            NewFolder(row.Group, null);
        }

        DrawMoveMenu(holding, besideTheRow);
        DrawTagMenus(row, count);

        ImGui.Separator();
        if (ImGui.MenuItem("Duplicate", Shortcuts.LabelOf(StudioCommand.DuplicateSelection), false, count > 0))
        {
            bench.DuplicateSelection();
        }

        if (row.Group is { } inFolder && ImGui.MenuItem(row.IsGroup ? "Select all in folder" : $"Select all in {GroupPath.LeafOf(inFolder)}"))
        {
            Selection.Select(bench.Scene.Within(inFolder));
        }

        ImGui.Separator();
        var kept = bench.Kept;
        if (ImGui.MenuItem(count > 0 && Selection.All.All(kept.Hidden.Contains) ? "Show" : "Hide", Shortcuts.LabelOf(StudioCommand.HideOrShowSelection), false, count > 0))
        {
            bench.HideOrShowSelection();
        }

        if (ImGui.MenuItem(count > 0 && Selection.All.All(kept.Locked.Contains) ? "Unlock" : "Lock", string.Empty, false, count > 0))
        {
            bench.LockOrUnlock([.. Selection.All]);
        }

        var isTheSolo = count > 0 && bench.Soloed.Count == count && Selection.All.All(bench.Soloed.Contains);
        if (ImGui.MenuItem(isTheSolo ? "End solo" : "Solo", string.Empty, false, count > 0))
        {
            bench.SoloOrNot([.. Selection.All]);
        }

        if (ImGui.MenuItem("Move to my feet", string.Empty, false, count > 0))
        {
            bench.MoveSelectionToMyFeet();
        }

        ImGui.Separator();
        if (ImGui.MenuItem(row.IsGroup ? "Delete folder and all in it" : "Delete", Shortcuts.LabelOf(StudioCommand.DeleteSelection)))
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
