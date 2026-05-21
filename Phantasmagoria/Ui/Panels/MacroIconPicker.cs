using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Macros;
using Phantasmagoria.Interop.Macros;
using Phantasmagoria.Storage;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Chooses an icon for a macro from any of the game's: by shelf and name, from those used lately, or by its number.
internal sealed class MacroIconPicker(IconCatalogue catalogue, GameIcon icons, StudioLayoutStore layouts, MacroIconKeeper keeper)
{
    private const string Choices = "macro-icons";
    private const string EveryJob = "Every job";

    private Action<int>? drawTileRow;
    private IconShelf shelf;
    private string search = string.Empty;
    private string group = string.Empty;
    private (IconShelf Shelf, string Search, string Group, Shelf? Read) searched = (IconShelf.Macro, string.Empty, string.Empty, null);
    private IconChoice[] found = [];
    private int tilesPerRow = 1;
    private int number;
    private MacroIconPick? current;
    private MacroIconPick? picked;

    private static float TileSide => MathF.Round(Kit.Scaled(38f));

    private static float RecentSide => MathF.Round(Kit.Scaled(28f));

    public void Open() => ImGui.OpenPopup(Choices);

    // Drawn beside whatever opened it. Answers with the icon chosen in this frame, if one was.
    public MacroIconPick? Draw(MacroIconPick shown)
    {
        ImGui.SetNextWindowSize(new Vector2(Kit.Scaled(460f), Kit.Scaled(480f)));
        using var choices = ImRaii.Popup(Choices);
        if (!choices)
        {
            return null;
        }

        (current, picked) = (shown, null);
        DrawShelfAndSearch();
        Kit.MutedWrapped(IconShelves.About(shelf, keeper.IsWanted));
        DrawUsedLately();
        using (var list = ImRaii.Child("icons", new Vector2(0f, MathF.Max(ImGui.GetContentRegionAvail().Y, 1f)), true))
        {
            if (list)
            {
                if (shelf == IconShelf.ByNumber)
                {
                    DrawByNumber();
                }
                else
                {
                    DrawShelf();
                }
            }
        }

        if (picked is { } pick)
        {
            layouts.Change(layout => layout.WithMacroIconUsed(pick));
            layouts.PersistChanges();
            ImGui.CloseCurrentPopup();
        }

        return picked;
    }

    private void DrawShelfAndSearch()
    {
        ImGui.SetNextItemWidth(Kit.Scaled(150f));
        using (var shelves = ImRaii.Combo("##shelf", IconShelves.Title(shelf)))
        {
            if (shelves)
            {
                foreach (var offered in IconShelves.All)
                {
                    if (ImGui.Selectable(IconShelves.Title(offered), offered == shelf) && offered != shelf)
                    {
                        (shelf, group, search) = (offered, string.Empty, string.Empty);
                    }
                }
            }
        }

        if (shelf == IconShelf.ByNumber)
        {
            return;
        }

        if (IconShelves.IsNarrowedByGroup(shelf) && catalogue.Of(shelf) is { Groups.Length: > 0 } read)
        {
            ImGui.SameLine();
            ImGui.SetNextItemWidth(Kit.Scaled(100f));
            using var groups = ImRaii.Combo("##group", group.Length > 0 ? group : EveryJob);
            if (groups)
            {
                if (ImGui.Selectable(EveryJob, group.Length == 0))
                {
                    group = string.Empty;
                }

                foreach (var offered in read.Groups)
                {
                    if (ImGui.Selectable(offered, offered == group))
                    {
                        group = offered;
                    }
                }
            }
        }

        ImGui.SameLine();
        Kit.Search("##search", shelf == IconShelf.Macro ? "Search by number" : "Search by name", ref search, ImGui.GetContentRegionAvail().X);
    }

    private void DrawUsedLately()
    {
        var lately = layouts.Layout.MacroIconsUsedLately;
        if (lately.Count == 0)
        {
            return;
        }

        Kit.Muted("Used lately");
        for (var index = 0; index < lately.Count; index++)
        {
            if (index > 0)
            {
                ImGui.SameLine(0f, Kit.Scaled(3f));
            }

            using var id = ImRaii.PushId(index);
            DrawTile(lately[index], RecentSide);
        }
    }

    private void DrawShelf()
    {
        var read = catalogue.Of(shelf);
        if (read is null)
        {
            Kit.Muted("Reading the game's names...");
            return;
        }

        if (!IconShelves.Lists(shelf, search))
        {
            Kit.EmptyState(
                FontAwesomeIcon.Search,
                "Search for one",
                $"Type {IconShelves.LettersBeforeListing(shelf)} letters or more of its name. There are too many here to show at once.");
            return;
        }

        if (searched != (shelf, search, group, read))
        {
            searched = (shelf, search, group, read);
            found = IconShelves.Find(read.Choices, search, group);
            ImGui.SetScrollY(0f);
        }

        if (found.Length == 0)
        {
            Kit.EmptyState(
                FontAwesomeIcon.Search,
                read.Choices.Length == 0 ? "Nothing to show" : "Nothing matches",
                read.Choices.Length == 0 ? "These icons could not be read from the game." : "Try fewer letters, or another kind of icon.");
            return;
        }

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        tilesPerRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X + spacing) / (TileSide + spacing)));
        RowClip.Draw((found.Length + tilesPerRow - 1) / tilesPerRow, TileSide, drawTileRow ??= DrawTileRow);
    }

    private void DrawTileRow(int row)
    {
        var first = row * tilesPerRow;
        var last = Math.Min(first + tilesPerRow, found.Length);
        for (var index = first; index < last; index++)
        {
            if (index > first)
            {
                ImGui.SameLine();
            }

            using var id = ImRaii.PushId(index);
            DrawTile(found[index].Pick, TileSide);
        }
    }

    private void DrawTile(MacroIconPick pick, float side)
    {
        var corner = ImGui.GetCursorScreenPos();
        var far = corner + new Vector2(side, side);
        if (ImGui.InvisibleButton("icon", new Vector2(side, side)))
        {
            picked = pick;
        }

        var hovered = ImGui.IsItemHovered();
        Kit.Tip(pick.CautionWhen(keeper.IsWanted) is { } caution ? $"{pick.Described}\nIcon {pick.Icon}\n{caution}" : $"{pick.Described}\nIcon {pick.Icon}");
        var canvas = ImGui.GetWindowDrawList();
        var rounding = Kit.Scaled(3f);
        canvas.AddRectFilled(corner, far, Palette.Packed(hovered ? Palette.Pressed : Palette.Raised), rounding);
        icons.DrawAt(corner + new Vector2(Kit.Scaled(2f)), pick.Icon, side - Kit.Scaled(4f));
        if (pick == current || hovered)
        {
            canvas.AddRect(corner, far, Palette.Packed(pick == current ? Palette.Accent : Palette.Faded(Palette.Accent, 0.6f)), rounding, ImDrawFlags.None, MathF.Max(2f, Kit.Scaled(2f)));
        }
    }

    private void DrawByNumber()
    {
        ImGui.AlignTextToFramePadding();
        Kit.Muted("Icon number");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(Kit.Scaled(160f));
        ImGui.InputInt("##number", ref number);
        number = Math.Clamp(number, 0, 999_999);
        var typed = (uint)number;
        var exists = icons.Exists(typed);
        ImGui.Spacing();
        var corner = ImGui.GetCursorScreenPos();
        var side = MathF.Round(Kit.Scaled(80f));
        ImGui.GetWindowDrawList().AddRectFilled(corner, corner + new Vector2(side, side), Palette.Packed(Palette.Raised), Kit.Scaled(4f));
        icons.Draw(typed, side);
        ImGui.Spacing();
        if (Kit.Button("Use this icon", null, exists ? null : number == 0 ? "Type an icon number first." : "No icon has that number."))
        {
            picked = new MacroIconPick(MacroIconKind.Numbered, typed);
        }

        if (number > 0 && !exists)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, "No icon has that number.", Palette.Caution);
        }
    }
}
