using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

// What a host writes on the selection: a name, a colour tag and a note for one item. A run of names and a tag for several.
// All three travel with the item to other hosts and are in the tableau guests receive, though no guest is shown them.
internal sealed class LabelEditor(Workbench bench)
{
    private const int NameBytes = ItemName.Longest * 4;
    private const int NoteBytes = ItemNote.Longest * 4;
    private static readonly IReadOnlySet<string> NothingFolded = new HashSet<string>();

    private string name = string.Empty;
    private string note = string.Empty;
    private string pattern = string.Empty;
    private bool nameIsBeingTyped;
    private bool noteIsBeingTyped;

    public void Draw(SelectionFacts facts)
    {
        using var grid = new PropertyGrid("label");
        if (!grid.Shown)
        {
            return;
        }

        if (facts.IsSingle && bench.Selection.Selected is { } id && bench.Scene.LabelOf(id) is { } label)
        {
            DrawOne(id, label);
        }
        else
        {
            DrawSeveral();
        }
    }

    // What is typed goes onto the item as it is typed, as one step to undo. The fields follow the item again once left.
    private void DrawOne(Guid id, ItemLabel label)
    {
        if (!nameIsBeingTyped)
        {
            name = label.Name ?? string.Empty;
        }

        PropertyGrid.Row("Name", "Your own name for this item, shown wherever hosts see it. Leave it empty to go by what the item is.");
        var workedOut = bench.Outline.FirstOrDefault(item => item.Id == id)?.Label ?? string.Empty;
        if (ImGui.InputTextWithHint("##name", workedOut, ref name, NameBytes))
        {
            var typed = name;
            bench.Apply(scene => scene.Named(id, typed), gesture: $"name {id}");
        }

        nameIsBeingTyped = ImGui.IsItemActive();

        PropertyGrid.Row("Tag", "A colour to filter by in the outliner.");
        if (PickedTag(label.Tag) is { } tag)
        {
            bench.Apply(scene => scene.Tagged(new HashSet<Guid> { id }, tag));
        }

        if (!noteIsBeingTyped)
        {
            note = label.Note ?? string.Empty;
        }

        PropertyGrid.Row("Notes", "A reminder for you and your co-hosts. Guests are never shown it.");
        if (ImGui.InputTextMultiline("##note", ref note, NoteBytes, new Vector2(-float.Epsilon, ImGui.GetTextLineHeight() * 3.5f)))
        {
            var typed = note;
            bench.Apply(scene => scene.Noted(id, typed), gesture: $"note {id}");
        }

        noteIsBeingTyped = ImGui.IsItemActive();
        if (note.Length > ItemNote.Longest)
        {
            Kit.Muted($"Only the first {ItemNote.Longest} characters are kept.");
        }
    }

    private void DrawSeveral()
    {
        var ids = bench.Selection.All.ToHashSet();
        PropertyGrid.Row("Name all", "Names the selected items in the order the outliner lists them. # stands for each one's number: \"Candle #\" gives Candle 1, Candle 2 and so on.");
        var clearing = ItemName.Clean(pattern) is null;
        var button = clearing ? "Clear names" : "Rename";
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - Kit.ButtonWidth(button) - ImGui.GetStyle().ItemSpacing.X, Kit.Scaled(60f)));
        ImGui.InputTextWithHint("##pattern", "Candle #", ref pattern, NameBytes);
        ImGui.SameLine();
        if (Kit.Button(button, clearing ? "Take the names off the selected items, so each goes by what it is." : $"{SceneLabels.Numbered(pattern, 1)}, {SceneLabels.Numbered(pattern, 2)} and so on."))
        {
            var inOrder = Outline.Rows(bench.Outline, OutlineFilter.Nothing, NothingFolded)
                .Where(row => !row.IsGroup && ids.Contains(row.Id))
                .Select(row => row.Id)
                .ToArray();
            var wanted = pattern;
            bench.Apply(scene => scene.NamedInTurn(inOrder, wanted));
        }

        PropertyGrid.Row("Tag", "Tags every selected item.");
        if (PickedTag(bench.Scene.TagSharedBy(ids)) is { } tag)
        {
            bench.Apply(scene => scene.Tagged(ids, tag));
        }
    }

    // A row of swatches, the first of them for no tag. Gives the tag clicked, if one was.
    private static int? PickedTag(int? held)
    {
        int? picked = null;
        var side = ImGui.GetFrameHeight();
        var canvas = ImGui.GetWindowDrawList();
        for (var tag = ColourTag.None; tag <= ColourTag.Count; tag++)
        {
            if (tag > ColourTag.None)
            {
                Kit.NextInRow(side);
            }

            var corner = ImGui.GetCursorScreenPos();
            var colour = ColourTag.ColourOf(tag) is { } tint ? new Vector4(tint, 1f) : Palette.Lifted;
            if (ImGui.ColorButton($"##tag {tag}", colour, ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop, new Vector2(side, side)))
            {
                picked = tag;
            }

            Kit.Tip(ColourTag.NameOf(tag));
            if (tag == ColourTag.None)
            {
                var inset = side * 0.3f;
                canvas.AddLine(corner + new Vector2(inset, side - inset), corner + new Vector2(side - inset, inset), Palette.Packed(Palette.Muted), Kit.Scaled(1.5f));
            }

            if (held == tag)
            {
                canvas.AddRect(corner, corner + new Vector2(side, side), Palette.Packed(Palette.Text), ImGui.GetStyle().FrameRounding, ImDrawFlags.None, Kit.Scaled(2f));
            }
        }

        return picked;
    }
}
