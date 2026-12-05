using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Effects;
using Phantasmagoria.Core.Furnishings;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Furnishing;
using Phantasmagoria.Ui.Panels.Inspector;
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
    private const int FramesARenameMayGoUndrawn = 2;

    private string words = string.Empty;
    private OutlineKind? kindShown;
    private bool onlyText;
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
    private (Scene? Scene, StageOutline? Kept) outOfPlayFor;
    private (int Hidden, int Locked) outOfPlay;
    private (Scene? Scene, Dictionary<Guid, EffectLook> Looks) effectLooks = (null, []);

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
        StopRenamingWhatIsOutOfSight();
        DrawHeader();

        dropHint = null;
        var summary = Summary();
        var footerHeight = FooterHeightFor(summary);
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

        DrawFooter(summary);
        AskBeforeDeletingMany();
        if (ImGui.GetDragDropPayload().IsNull)
        {
            dragged = null;
        }
    }

    private void FollowTheOutline()
    {
        var (items, kept) = (bench.Outline, bench.Kept);
        filter = new OutlineFilter(words, kindShown, tagShown, onlyText);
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

    // A name being typed on a line that is no longer drawn (scrolled away, or the panel was away) could never be finished.
    private void StopRenamingWhatIsOutOfSight()
    {
        if (renaming is { } edit && ImGui.GetFrameCount() - edit.LastDrawnInFrame > FramesARenameMayGoUndrawn)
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
        if (Kit.IconButton(FontAwesomeIcon.FolderPlus, "New folder"))
        {
            NewFolder(FolderAtTheCursor(), null);
        }

        ImGui.SameLine();
        var allFolded = folders.Count > 0 && folders.All(bench.Kept.Folded.Contains);
        if (Kit.IconButton(
                allFolded ? FontAwesomeIcon.ExpandAlt : FontAwesomeIcon.CompressAlt,
                allFolded ? "Unfold every folder" : "Fold every folder",
                folders.Count == 0 ? "No folders yet." : null))
        {
            var all = folders;
            bench.Keep(kept => kept.Folding(all, !allFolded));
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.CheckDouble, Shortcuts.WithShortcut("Select everything", StudioCommand.SelectEverything), bench.Outline.Count == 0 ? "The scene is empty." : null))
        {
            bench.SelectEverything();
        }

        DrawKindChip("All", null, null);
        DrawKindChip("Furnishings", OutlineKind.Furnishing, "Includes text, pictures and models");
        if (bench.Scene.Furnishings.Exists(item => item.Model.IsText) || onlyText)
        {
            DrawKindChip("Text", OutlineKind.Furnishing, "Text signs only", text: true);
        }

        DrawKindChip("Lights", OutlineKind.Light, null);
        DrawKindChip("Effects", OutlineKind.Effect, null);
        if (bench.Scene.Zones.Count > 0 || kindShown == OutlineKind.Zone)
        {
            DrawKindChip("Zones", OutlineKind.Zone, null);
        }
    }

    private void DrawKindChip(string label, OutlineKind? kind, string? tip, bool text = false)
    {
        if (kind is not null)
        {
            Kit.NextInRow(Kit.ButtonWidth(label));
        }

        var lit = kindShown == kind && onlyText == text;
        using var fill = ImRaii.PushColor(ImGuiCol.Button, lit ? Palette.Faded(Palette.Accent, 0.3f) : Palette.Lifted);
        using var ink = ImRaii.PushColor(ImGuiCol.Text, lit ? Palette.Accent : Palette.Muted);
        using var round = ImRaii.PushStyle(ImGuiStyleVar.FrameRounding, ImGui.GetFrameHeight() / 2f);
        if (ImGui.Button(label))
        {
            (kindShown, onlyText) = (kind, text);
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
            Kit.EmptyState(FontAwesomeIcon.Cubes, "Nothing placed yet", "Place something from the Library.");
            return;
        }

        if (rows.Count == 0)
        {
            Kit.EmptyState(FontAwesomeIcon.Search, "Nothing matches", "Try another kind, tag or name.");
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
            bench.LookAtTheSelection();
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
        bench.LookAtTheSelection();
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
                allLocked ? $"Unlock {what}" : $"Lock {what} against changes",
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
                if (row.Kind == OutlineKind.Effect && LookOf(row.Id) is { } look)
                {
                    var side = ImGui.GetFontSize() * 0.75f;
                    var top = new Vector2(x, corner.Y + (size.Y - side) / 2f);
                    canvas.AddRectFilled(top, top + new Vector2(side), Palette.Packed(EffectEditor.Swatch(look)), Kit.Scaled(2f));
                    canvas.AddRect(top, top + new Vector2(side), Palette.Packed(Palette.Border), Kit.Scaled(2f));
                    x += side + style.ItemInnerSpacing.X * 2f;
                }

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
                var icon = row.Model is { } placed ? IconOf(placed) : IconOf(row.Kind);
                DrawIcon(canvas, icon, new Vector2(x, textTop), outOfSight ? Palette.Faded(TintOf(row.Kind), 0.5f) : TintOf(row.Kind));
            }

            x += iconSide + style.ItemInnerSpacing.X;
            DrawTagDot(canvas, new Vector2(x + TagZone / 2f - Kit.Scaled(2f), corner.Y + size.Y / 2f), row.Tag);
            x += TagZone;
            if (withLabel)
            {
                if (row.Kind == OutlineKind.Effect && LookOf(row.Id) is { } look)
                {
                    var side = ImGui.GetFontSize() * 0.75f;
                    var top = new Vector2(x, corner.Y + (size.Y - side) / 2f);
                    canvas.AddRectFilled(top, top + new Vector2(side), Palette.Packed(EffectEditor.Swatch(look)), Kit.Scaled(2f));
                    canvas.AddRect(top, top + new Vector2(side), Palette.Packed(Palette.Border), Kit.Scaled(2f));
                    x += side + style.ItemInnerSpacing.X * 2f;
                }

                canvas.AddText(new Vector2(x, textTop), Palette.Packed(ink), row.Label);
                var after = x + ImGui.CalcTextSize(row.Label).X + style.ItemInnerSpacing.X * 2f;
                if (row.Note is not null)
                {
                    DrawIcon(canvas, FontAwesomeIcon.StickyNote, new Vector2(after, textTop), Palette.Faded(Palette.Caution, 0.7f));
                    after += Kit.IconWidth(FontAwesomeIcon.StickyNote) + style.ItemInnerSpacing.X * 2f;
                }

                // A zone's content says which zone it is in, fainter while that zone's content is not being shown here.
                if (bench.ZoneOf(row.Id) is { } zone)
                {
                    var zoneInk = Palette.Faded(Palette.Accent, bench.SubStages.IsLetIn(zone) ? 0.9f : 0.45f);
                    DrawIcon(canvas, FontAwesomeIcon.Bullseye, new Vector2(after, textTop), zoneInk);
                    after += Kit.IconWidth(FontAwesomeIcon.Bullseye) + style.ItemInnerSpacing.X;
                    var zoneName = bench.LabelOf(zone);
                    canvas.AddText(new Vector2(after, textTop), Palette.Packed(zoneInk), zoneName);
                    after += ImGui.CalcTextSize(zoneName).X + style.ItemInnerSpacing.X * 2f;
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

    // The look of an effect that is not drawn as the game draws it, for the swatch on its row.
    private EffectLook? LookOf(Guid id)
    {
        if (!ReferenceEquals(effectLooks.Scene, bench.Scene))
        {
            effectLooks = (bench.Scene, bench.Scene.Effects.Where(effect => effect.Look is { IsPlain: false }).ToDictionary(effect => effect.Id, effect => effect.Drawn));
        }

        return effectLooks.Looks.GetValueOrDefault(id);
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

    public static FontAwesomeIcon IconOf(FurnishingModel model) =>
        model.IsText ? FontAwesomeIcon.Font
        : model.IsPoster ? FontAwesomeIcon.Image
        : model.IsMade ? FontAwesomeIcon.Cube
        : model.IsScenery ? FontAwesomeIcon.Mountain
        : FontAwesomeIcon.Couch;

    private static FontAwesomeIcon IconOf(OutlineKind kind) => kind switch
    {
        OutlineKind.Light => FontAwesomeIcon.Lightbulb,
        OutlineKind.Effect => FontAwesomeIcon.Magic,
        OutlineKind.Zone => FontAwesomeIcon.Bullseye,
        _ => FontAwesomeIcon.Couch,
    };

    private static Vector4 TintOf(OutlineKind kind) => kind switch
    {
        OutlineKind.Light => Palette.Caution,
        OutlineKind.Effect => Palette.Accent,
        OutlineKind.Zone => Palette.Cool,
        _ => Palette.Muted,
    };

    // An item's name is something hosts write for hosts, so a guest's studio offers it for folders only.
    private bool CanRename(OutlineRow row) => row.IsGroup || bench.ShowsWhatHostsWrote;

    private void BeginRenaming(OutlineKey key, string text, string? gesture = null) => renaming = new Renaming(key, text, gesture);

    private void DrawRenaming(OutlineRow row, Renaming edit, Vector2 corner, Vector2 size)
    {
        edit.LastDrawnInFrame = ImGui.GetFrameCount();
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
        (words, kindShown, tagShown, onlyText) = (string.Empty, null, null, false);
        var gesture = Gesture.AcrossActions($"new folder {++foldersMade}");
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
        DrawZoneMenu(count);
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
            Delete(row.IsGroup ? bench.Scene.Within(row.Group!).ToHashSet() : [.. Selection.All], row.IsGroup ? row.Group : null);
        }
    }

    // Which zone the selected items are content of. Zones themselves belong to none.
    private void DrawZoneMenu(int count)
    {
        var zones = bench.Scene.Zones;
        var facts = bench.Facts;
        using var menu = ImRaii.Menu("Shown in", count > 0 && facts.CanBeZoned && (!zones.IsEmpty || facts.AnyIsZoned));
        if (!menu)
        {
            return;
        }

        var ids = Selection.All.ToHashSet();
        if (ImGui.MenuItem(ZoneEditor.Everywhere, string.Empty, facts is { AnyIsZoned: false }))
        {
            bench.PutInZone(ids, null);
        }

        foreach (var zone in zones)
        {
            if (ImGui.MenuItem($"{bench.LabelOf(zone.Id)}##{zone.Id}", string.Empty, facts.SharedZone == zone.Id))
            {
                bench.PutInZone(ids, zone.Id);
            }
        }
    }

    private void DrawMoveMenu(OutlineDrag holding, string? besideTheRow)
    {
        using var menu = ImRaii.Menu("Move to folder");
        if (!menu)
        {
            return;
        }

        void Entry(string label, string? target)
        {
            if (ImGui.MenuItem(label, string.Empty, false, OutlineMoves.WhyNotInto(bench.Scene, folders, holding, target) is null))
            {
                Drop(holding, target);
            }
        }

        Entry("Top level", null);
        foreach (var folder in folders.Order(NaturalOrder.Instance))
        {
            Entry(folder, folder);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("New folder…"))
        {
            NewFolder(besideTheRow, holding);
        }
    }

    private void DrawTagMenus(OutlineRow row, int count)
    {
        using (var tags = ImRaii.Menu("Colour tag", count > 0))
        {
            if (tags)
            {
                var ids = Selection.All.ToHashSet();
                var shared = bench.Scene.TagSharedBy(ids);
                if (ImGui.MenuItem("No tag", string.Empty, shared == ColourTag.None))
                {
                    bench.Apply(scene => scene.Tagged(ids, ColourTag.None));
                }

                foreach (var tag in ColourTag.All)
                {
                    if (TagEntry(tag, shared == tag))
                    {
                        bench.Apply(scene => scene.Tagged(ids, tag));
                    }
                }
            }
        }

        if (!row.IsGroup)
        {
            return;
        }

        using var colours = ImRaii.Menu("Folder colour");
        if (!colours)
        {
            return;
        }

        var folder = row.Group!;
        var held = bench.Kept.ColourOf(folder);
        Kit.Muted("Only you see this colour");
        if (ImGui.MenuItem("No colour", string.Empty, held == ColourTag.None))
        {
            bench.Keep(kept => kept.Coloured(folder, ColourTag.None));
        }

        foreach (var tag in ColourTag.All)
        {
            if (TagEntry(tag, held == tag))
            {
                bench.Keep(kept => kept.Coloured(folder, tag));
            }
        }
    }

    private static bool TagEntry(int tag, bool chosen)
    {
        var corner = ImGui.GetCursorScreenPos();
        var room = ImGui.GetFontSize() * 1.2f;
        var picked = ImGui.MenuItem($"##tag {tag}", string.Empty, chosen);
        var canvas = ImGui.GetWindowDrawList();
        DrawTagDot(canvas, corner + new Vector2(room / 2f, ImGui.GetTextLineHeight() / 2f), tag);
        canvas.AddText(corner + new Vector2(room, 0f), Palette.Packed(Palette.Text), ColourTag.NameOf(tag));
        return picked;
    }

    // The space under the last line: a place to drop for the top level, to click for no selection, and to make a folder.
    private void DrawTheRest()
    {
        var rest = ImGui.GetContentRegionAvail();
        var corner = ImGui.GetCursorScreenPos();
        var size = new Vector2(MathF.Max(rest.X, 1f), MathF.Max(rest.Y, ImGui.GetFrameHeight()));
        if (ImGui.InvisibleButton("rest", size))
        {
            Selection.Select([]);
            cursor = null;
        }

        TakeADrop(null, corner, size);
        using var menu = ImRaii.ContextPopupItem(RestMenu);
        if (!menu)
        {
            return;
        }

        if (ImGui.MenuItem("New folder"))
        {
            NewFolder(null, null);
        }

        if (ImGui.MenuItem("Select everything", Shortcuts.LabelOf(StudioCommand.SelectEverything), false, bench.Outline.Count > 0))
        {
            bench.SelectEverything();
        }

        if (ImGui.MenuItem("End solo", string.Empty, false, bench.Soloed.Count > 0))
        {
            bench.EndSolo();
        }
    }

    private void ListenToKeys()
    {
        if (!listHasFocus || renaming is not null || rows.Count == 0 || ImGui.GetIO().WantTextInput)
        {
            return;
        }

        var from = cursor ?? (Selection.Selected is { } id ? new OutlineKey(id) : null);
        var at = from is { } key ? Outline.IndexOf(rows, key) : -1;
        // With the outliner in front, Delete on a folder's line takes the folder too while the folder is what is selected, and asks first when it holds a lot.
        if (at >= 0 && rows[at] is { IsGroup: true } onFolder && Selection.All.SetEquals(onFolder.Members))
        {
            bench.DeleteInstead = () => Delete(bench.Scene.Within(onFolder.Group!).ToHashSet(), onFolder.Group);
        }
        else if (Selection.All.Count > 0)
        {
            bench.DeleteInstead = () => Delete([.. Selection.All], null);
        }

        if (ImGui.IsKeyPressed(ImGuiKey.DownArrow))
        {
            StepTo(Outline.Stepped(rows, from, 1));
        }
        else if (ImGui.IsKeyPressed(ImGuiKey.UpArrow))
        {
            StepTo(Outline.Stepped(rows, from, -1));
        }
        else if (at >= 0 && ImGui.IsKeyPressed(ImGuiKey.LeftArrow))
        {
            if (rows[at] is { IsGroup: true, IsFolded: false } open && !filter.IsOn)
            {
                Fold(open.Group!, true);
            }
            else
            {
                StepTo(Outline.ParentOf(rows, at));
            }
        }
        else if (at >= 0 && rows[at].IsGroup && ImGui.IsKeyPressed(ImGuiKey.RightArrow))
        {
            if (rows[at].IsFolded)
            {
                Fold(rows[at].Group!, false);
            }
            else
            {
                StepTo(Outline.Stepped(rows, from, 1));
            }
        }
        else if (at >= 0 && CanRename(rows[at]) && ImGui.IsKeyPressed(ImGuiKey.F2, false))
        {
            cursor = rows[at].Key;
            BeginRenaming(rows[at].Key, rows[at].Label);
        }
    }

    private void StepTo(int index)
    {
        if (index < 0)
        {
            return;
        }

        var row = rows[index];
        cursor = row.Key;
        cursorWantsToBeSeen = true;
        if (row.IsGroup)
        {
            Selection.Select(row.Members);
        }
        else if (ImGui.GetIO().KeyShift && Selection.Selected is { } anchor)
        {
            Selection.Select(Outline.Range(rows, anchor, row.Id).Reverse());
        }
        else
        {
            Selection.Selected = row.Id;
        }
    }

    private void Delete(HashSet<Guid> ids, string? folder)
    {
        if (ids.Count > MostDeletedUnasked)
        {
            askedToDelete = (ids, folder);
            deleteQuestionIsDue = true;
        }
        else
        {
            DeleteNow(ids, folder);
        }
    }

    private void DeleteNow(HashSet<Guid> ids, string? folder)
    {
        var before = bench.Scene.ItemCount();
        if (ids.Count > 0 && !bench.ApplyKeepingFolders(scene => scene.Without(ids).Rehomed()))
        {
            return;
        }

        if (folder is not null)
        {
            bench.Keep(kept => kept.WithoutFolder(folder));
        }

        if (before - bench.Scene.ItemCount() is > 0 and var deleted)
        {
            bench.Say(deleted == 1 ? "Deleted 1 item." : $"Deleted {deleted} items.");
        }
    }

    // Asked from a menu, so the question opens here, outside the menu that is closing.
    private void AskBeforeDeletingMany()
    {
        if (deleteQuestionIsDue)
        {
            deleteQuestionIsDue = false;
            ImGui.OpenPopup(DeleteQuestion);
        }

        if (askedToDelete is not { } asked)
        {
            return;
        }

        var what = asked.Folder is { } folder ? $"The folder {GroupPath.LeafOf(folder)} and the {asked.Ids.Count} items in it" : $"{asked.Ids.Count} items";
        if (Confirm.Asked(DeleteQuestion, $"{what} will be deleted.", "Delete them"))
        {
            askedToDelete = null;
            DeleteNow(asked.Ids, asked.Folder);
        }
        else if (!ImGui.IsPopupOpen(DeleteQuestion))
        {
            askedToDelete = null;
        }
    }

    private void DrawFooter(string summary)
    {
        ImGui.AlignTextToFramePadding();
        if (renaming?.Refusal is { } refusal)
        {
            ImGui.TextColored(Palette.Bad, refusal);
            return;
        }

        if (dropHint is { } hint)
        {
            ImGui.TextColored(hint.IsBad ? Palette.Bad : Palette.Accent, hint.Text);
            return;
        }

        if (bench.Soloed.Count > 0)
        {
            if (Kit.Button("End solo", $"{bench.Soloed.Count} soloed. The rest is hidden for you.", colour: Palette.Accent))
            {
                bench.EndSolo();
            }

            ImGui.SameLine();
        }

        ImGui.PushTextWrapPos(0f);
        Kit.Muted(summary);
        ImGui.PopTextWrapPos();
        Kit.Tip("Ctrl-click adds or removes. Shift-click selects a range. Double-click or F2 renames. Drag onto a folder to move. Right-click for more.");
    }

    private string Summary()
    {
        var scene = bench.Scene;
        var summary = $"{Counted.Of(scene.Furnishings.Count, "furnishing")} · {Counted.Of(scene.Lights.Count, "light")} · {Counted.Of(scene.Effects.Count, "effect")}";
        if (scene.Zones.Count > 0)
        {
            summary += $" · {Counted.Of(scene.Zones.Count, "zone")}";
        }

        if (Selection.All.Count > 0)
        {
            summary += $" · selected: {bench.Facts.Describe()}";
        }

        var (hidden, locked) = HiddenAndLockedInTheScene();
        return hidden + locked > 0 ? $"{summary} · {hidden} hidden, {locked} locked" : summary;
    }

    // What is kept about items names some that an undo could bring back. Only those in the scene now are counted.
    private (int Hidden, int Locked) HiddenAndLockedInTheScene()
    {
        var (scene, kept) = (bench.Scene, bench.Kept);
        if (!ReferenceEquals(outOfPlayFor.Scene, scene) || !ReferenceEquals(outOfPlayFor.Kept, kept))
        {
            var inTheScene = scene.Ids();
            outOfPlayFor = (scene, kept);
            outOfPlay = (kept.Hidden.Count(inTheScene.Contains), kept.Locked.Count(inTheScene.Contains));
        }

        return outOfPlay;
    }

    // A narrow panel wraps the summary, and the list gives up the lines it needs.
    private float FooterHeightFor(string summary)
    {
        var style = ImGui.GetStyle();
        var beside = bench.Soloed.Count > 0 ? Kit.ButtonWidth("End solo") + style.ItemSpacing.X : 0f;
        var wrapped = ImGui.CalcTextSize(summary, false, MathF.Max(ImGui.GetContentRegionAvail().X - beside, 1f)).Y;
        return MathF.Max(ImGui.GetFrameHeight(), wrapped + style.FramePadding.Y * 2f) + style.ItemSpacing.Y;
    }

    private sealed class Renaming(OutlineKey key, string text, string? gesture)
    {
        public OutlineKey Key => key;

        public string? Gesture => gesture;

        public string Text { get; set; } = text;

        public bool WantsFocus { get; set; } = true;

        public string? Refusal { get; set; }

        public int LastDrawnInFrame { get; set; } = ImGui.GetFrameCount();
    }
}
