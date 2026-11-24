using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

internal sealed class GroupingEditor(Workbench bench)
{
    private const int GroupNameBytes = GroupPath.Longest * 4;

    private string groupName = string.Empty;

    public void Draw(SelectionFacts facts)
    {
        var selection = bench.Selection;
        Kit.Muted(facts.SharedGroup is { } shared ? $"In group {shared}" : facts.AnyIsGrouped ? "In more than one group" : "Not in a group");
        Kit.Tip("A folder in the outliner. Dance floor/Rig nests one. Chases run across a folder's lights.");

        // The name takes what the buttons leave. Too little, and the buttons go below it.
        var buttons = Kit.ButtonWidth("Group") + Kit.ButtonWidth("Ungroup") + ImGui.GetStyle().ItemSpacing.X * 2f;
        var beside = Kit.FieldBeside(buttons);
        ImGui.InputTextWithHint("##group-name", "Name, or Folder/Name", ref groupName, GroupNameBytes);
        var name = GroupPath.Clean(groupName);

        Kit.BesideOrBelow(beside);


        var whyNotGroup = name is null ? $"A name of up to {GroupName.Longest} characters, at most {GroupPath.Deepest} deep." : name == facts.SharedGroup ? "Already in this group." : null;
        if (Kit.Button("Group##make", null, whyNotGroup) && name is not null)
        {
            var ids = selection.All.ToHashSet();
            bench.Apply(scene => scene.Grouped(ids, name));
        }

        ImGui.SameLine();
        if (Kit.Button("Ungroup", null, facts.AnyIsGrouped ? null : "Nothing selected is in a group."))
        {
            var ids = selection.All.ToHashSet();
            bench.Apply(scene => scene.Grouped(ids, null));
        }

        if (facts.SharedGroup is { } group)
        {
            var members = bench.Scene.MembersOf(group);
            if (Kit.Button("Select whole group", whyNot: members.Count > facts.Count ? null : "Already all selected."))
            {
                selection.Select(members);
            }
        }
    }
}
