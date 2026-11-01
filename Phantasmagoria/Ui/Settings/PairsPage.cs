using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Settings;

// Pairing with another account by handle, so each can see the changes at the other's own house. Nothing here tells whether a handle belongs to anyone.
internal sealed class PairsPage(LanternLink link) : ISettingsPage
{
    private const int HandleLength = 16;

    private string theirHandle = string.Empty;

    public string Title => "Pairs";

    public void Draw()
    {
        if (link.State != LinkState.Linked || link.Me is not { } me)
        {
            Kit.MutedWrapped("Link this device on the Lantern tab first.");
            return;
        }

        link.KeepPairsCurrent();
        ImGui.TextWrapped("A pair sees the changes at your own house, nothing else. Add each other's handle to pair.");
        ImGui.Spacing();
        Kit.Heading("Your handle");
        ImGui.TextColored(Palette.Accent, me.Account.Handle);
        ImGui.SameLine();
        if (Kit.IconTextButton(FontAwesomeIcon.Copy, "Copy", "Give it to the person you want to pair with."))
        {
            ImGui.SetClipboardText(me.Account.Handle);
        }

        ImGui.Spacing();
        Kit.Heading("Add a pair");
        DrawAsking(me);
        ImGui.Spacing();
        Kit.Heading("Your pairs");
        DrawPairs();
        ImGui.Spacing();
        Kit.Heading("Your own house");
        Kit.MutedWrapped(me.Troupes.Any(troupe => troupe.IsOwnHouse)
            ? "Your pairs see the house you register as your own (Lantern tab, under Here)."
            : "Not set up. Stand inside your house and register it under Here on the Lantern tab.");

        if (link.LastProblem is { } problem)
        {
            ImGui.Spacing();
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Bad);
        }
    }

    private void DrawAsking(Me me)
    {
        var handle = Pair.Tidied(theirHandle);
        var whyNot = !Pair.LooksLikeAHandle(handle) ? "Enter their handle, like PHM-ABC234."
            : handle == me.Account.Handle ? "That's your own handle."
            : null;
        var beside = Kit.FieldBeside(Kit.IconTextButtonWidth(FontAwesomeIcon.UserPlus, "Add pair") + ImGui.GetStyle().ItemSpacing.X);
        if (ImGui.InputTextWithHint("##their-handle", "their handle, e.g. PHM-ABC234", ref theirHandle, HandleLength))
        {
            theirHandle = theirHandle.ToUpperInvariant();
        }

        Kit.BesideOrBelow(beside);
        if (Kit.IconTextButton(FontAwesomeIcon.UserPlus, "Add pair", "Paired once they add yours too.", whyNot))
        {
            link.AskToPair(handle);
            theirHandle = string.Empty;
        }

        if (link.PairsNotice is { } notice)
        {
            Kit.MutedWrapped(notice);
        }
    }

    private void DrawPairs()
    {
        if (link.Pairs is not { } pairs)
        {
            Kit.Muted("Asking Lantern…");
        }
        else if (pairs.Count == 0)
        {
            Kit.MutedWrapped("No pairs yet. Swap handles with someone and add each other.");
        }
        else
        {
            using var table = ImRaii.Table("pairs", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
            if (table)
            {
                ImGui.TableSetupColumn("Who", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("State", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn(string.Empty, ImGuiTableColumnFlags.WidthFixed, Kit.ButtonWidth("Withdraw request"));
                ImGui.TableHeadersRow();
                foreach (var pair in pairs)
                {
                    DrawPair(pair);
                }
            }
        }

        if (Kit.IconTextButton(FontAwesomeIcon.Sync, "Refresh##pairs", "Reloads your pairs."))
        {
            link.RefreshPairs();
        }
    }

    private void DrawPair(Pair pair)
    {
        using var id = ImRaii.PushId(pair.Handle);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextUnformatted(pair.Name);
        if (pair.DisplayName is not null)
        {
            Kit.Muted(pair.Handle);
        }

        ImGui.TableNextColumn();
        ImGui.TextColored(pair.IsPaired ? Palette.Good : Palette.Caution, pair.IsPaired ? "Paired" : "Waiting for them");
        Kit.Muted($"{(pair.IsPaired ? "Paired" : "Asked")} {Pair.Age(pair.SinceSecondsAgo)}");
        ImGui.TableNextColumn();
        var withdrawn = pair.IsPaired
            ? Confirm.Button("Unpair", $"Unpair from {pair.Name}? Neither of you sees the other's house changes.", "Unpair")
            : Confirm.Button("Withdraw request", $"Withdraw your request to {pair.Name}?", "Withdraw request");
        if (withdrawn)
        {
            link.Unpair(pair);
        }
    }
}
