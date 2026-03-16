using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels.Inspector;

internal sealed class GroupingEditor(Workbench bench)
{
    private const int GroupNameBytes = GroupName.Longest * 4;

    private string groupName = string.Empty;

    public void Draw(SelectionFacts facts)
    {
        var selection = bench.Selection;
        Kit.Muted(facts.SharedGroup is { } shared ? $"In group {shared}" : facts.AnyIsGrouped ? "In more than one group" : "Not in a group");

        var buttons = Kit.ButtonWidth("Group") + Kit.ButtonWidth("Ungroup") + ImGui.GetStyle().ItemSpacing.X * 2f;
        ImGui.SetNextItemWidth(MathF.Max(ImGui.GetContentRegionAvail().X - buttons, Kit.Scaled(80f)));
        ImGui.InputTextWithHint("##group-name", "a short name", ref groupName, GroupNameBytes);
        var name = GroupName.Clean(groupName);

        ImGui.SameLine();
        var whyNotGroup = name is null ? $"Type a name of up to {GroupName.Longest} characters." : name == facts.SharedGroup ? "The selection is already this group." : null;
        if (Kit.Button("Group", "Put the selection in a group of this name.", whyNotGroup) && name is not null)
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
            if (Kit.Button("Select whole group", whyNot: members.Count > facts.Count ? null : "The whole group is selected already."))
            {
                selection.Select(members);
            }
        }
    }
}
