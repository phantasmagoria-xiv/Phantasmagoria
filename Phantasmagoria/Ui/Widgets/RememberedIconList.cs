using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Macros;
using Phantasmagoria.Interop.Macros;

namespace Phantasmagoria.Ui.Widgets;

// The macros whose icons Phantasmagoria sets again, each with a way to stop.
internal sealed class RememberedIconList(MacroIconKeeper keeper, GameIcon icons)
{
    public void Draw()
    {
        Kit.Heading("Macro icons");
        var wanted = keeper.IsWanted;
        if (ImGui.Checkbox("Set macro icons again at login", ref wanted))
        {
            keeper.IsWanted = wanted;
        }

        Kit.Tip("The game forgets status effect icons and icons picked by number. On: they're set again at login. Nothing else changes.");
        Kit.MutedWrapped("Set again at login and when User Macros closes. A macro edited, moved or deleted in the game leaves this list.");

        var remembered = keeper.Remembered;
        if (remembered.Count == 0)
        {
            Kit.Muted("No macro icons to keep.");
            return;
        }

        var playing = keeper.Playing;
        var side = ImGui.GetFrameHeight();
        using (var table = ImRaii.Table("remembered-icons", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoSavedSettings))
        {
            if (table)
            {
                ImGui.TableSetupColumn("Slot", ImGuiTableColumnFlags.WidthStretch, 1.4f);
                ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch, 1.6f);
                ImGui.TableSetupColumn("Icon", ImGuiTableColumnFlags.WidthStretch, 2f);
                ImGui.TableSetupColumn("##forget", ImGuiTableColumnFlags.WidthFixed, Kit.ButtonWidth("Forget"));
                ImGui.TableHeadersRow();
                for (var index = 0; index < remembered.Count; index++)
                {
                    DrawRow(remembered[index], index, playing, side);
                }
            }
        }

        if (Kit.Button("Forget all", "Stops setting these icons. Macros stay."))
        {
            keeper.ForgetAll();
        }
    }

    private void DrawRow(RememberedIcon macro, int index, ulong playing, float side)
    {
        using var id = ImRaii.PushId(index);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(macro.Place);
        if (!macro.IsLookedAfterBy(playing))
        {
            Kit.Muted(playing == 0 ? "Set at its character's login" : "Another character's");
        }

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(macro.Name);
        Kit.Tip(macro.Text);
        ImGui.TableNextColumn();
        icons.Draw(macro.Icon, side);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(macro.IconName.Length > 0 ? macro.IconName : $"Icon {macro.Icon}");
        Kit.Tip($"Icon {macro.Icon}");
        ImGui.TableNextColumn();
        if (Kit.Button("Forget", "Stops setting this icon. The macro stays."))
        {
            keeper.Forget(macro);
        }
    }
}
