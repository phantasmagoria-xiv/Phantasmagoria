using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Macros;
using Phantasmagoria.Interop.Macros;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Makes a game macro that fires a cue or brings the stage back, in the slot the player picks, so it can go on a hotbar,
// under any icon of the game's.
// A macro's name and lines are written only by the Create and Replace buttons here. An icon the game does not keep is
// remembered when one of them is written, for the keeper to set again.
internal sealed class MacroMaker(CueDeck deck, GameMacros macros, MacroIcons macroIcons, GameIcon icons, MacroIconPicker picker, MacroIconKeeper keeper)
{
    private const string Title = "Make a macro###make-a-macro";
    private const string ReplaceQuestion = "replace-macro";
    private const float Width = 380f;
    private const long RereadSlotsAfterMs = 1000;
    private const string SlotChanged = "That slot changed while you were choosing. Look at it again before writing to it.";

    // The middle of the Studio window, where the dialog opens.
    public Func<Vector2?> CentreOn { get; init; } = () => null;

    private bool wanted;
    private bool isOpen;
    private int lastDrawnFrame;
    private MacroDeed deed;
    private Guid? cueId;
    private string label = string.Empty;
    private string name = string.Empty;
    private MacroIconPick icon = new(MacroIconKind.Macro, 0);
    private MacroSet set;
    private int slot = -1;
    private bool slotIsChosen;
    private IReadOnlyList<MacroSlot>? slots;
    private long slotsReadAt;
    private MacroSlot replacing = MacroSlot.Free;
    private HeldMacro? replacingAll;
    private string? outcome;
    private bool outcomeIsBad;

    public void Offer(MacroDeed what, Cue? cue = null)
    {
        (deed, cueId, label) = (what, cue?.Id, cue?.Label ?? string.Empty);
        (name, icon) = (ShowMacro.NameFor(deed, label), macroIcons.UsualFor(deed));
        (set, outcome) = (MacroSet.Individual, null);
        ForgetSlots();
        wanted = true;
    }

    // Drawn every frame by the cue pad, which a guest of a closed stage is never shown.
    public void Draw()
    {
        var frame = ImGui.GetFrameCount();
        if (frame - lastDrawnFrame > 1)
        {
            isOpen = false;
        }

        lastDrawnFrame = frame;
        if (wanted)
        {
            ImGui.OpenPopup(Title);
            (wanted, isOpen) = (false, true);
        }

        if (!isOpen)
        {
            return;
        }

        ImGui.SetNextWindowSize(new Vector2(Kit.Scaled(Width), 0f));
        ImGui.SetNextWindowPos(CentreOn() ?? ImGui.GetMainViewport().GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        using var dialog = ImRaii.PopupModal(Title, ref isOpen, ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings);
        if (dialog)
        {
            DrawContents();
        }
    }

    private void DrawContents()
    {
        var whyNotThisCue = FollowTheCue();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(ShowMacro.Does(deed, label));
        ImGui.PopTextWrapPos();
        if (cueId is not null)
        {
            DrawFireOrStop();
        }

        var whyNotWrite = macros.WhyNot;
        var held = whyNotWrite is null ? Slots() : null;
        ImGui.Spacing();
        using (var grid = new PropertyGrid("macro"))
        {
            if (grid.Shown)
            {
                PropertyGrid.Row("Name", $"Up to {MacroLimits.NameLength} characters.");
                ImGui.InputText("##name", ref name, MacroLimits.NameLength * 4);
                PropertyGrid.Row("Icon");
                DrawIcon();
                if (held is not null)
                {
                    PropertyGrid.Row("Kept with", "Individual macros belong to this character. Shared macros belong to every character played on this computer.");
                    DrawSet();
                    PropertyGrid.Row("Slot", "Where in the game's User Macros window it goes. Filled squares already hold a macro; hover one to see which.");
                    DrawSlots(held);
                }
            }
        }

        if (held is null)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, whyNotWrite ?? "The game's macros cannot be read just now.", Palette.Caution);
        }
        else
        {
            DrawChosenSlot(held);
        }

        if (icon.CautionWhen(keeper.IsWanted) is { } caution)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, caution, Palette.Caution);
        }

        var macro = ShowMacro.For(deed, label, name, icon);
        ImGui.Spacing();
        Kit.Heading("Macro text");
        Kit.Muted($"\"{macro.Name}\":");
        ImGui.PushTextWrapPos(0f);
        ImGui.TextUnformatted(macro.Text);
        ImGui.PopTextWrapPos();
        if (whyNotThisCue is not null)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, whyNotThisCue, Palette.Caution);
        }

        ImGui.Spacing();
        DrawButtons(macro, held, whyNotThisCue, whyNotWrite);
        if (outcome is not null)
        {
            Kit.Notice(outcomeIsBad ? FontAwesomeIcon.ExclamationTriangle : FontAwesomeIcon.Check, outcome, outcomeIsBad ? Palette.Bad : Palette.Good);
        }
    }

    // A cue can be renamed or removed by another host while this is open. Answers with why its macro would miss it.
    private string? FollowTheCue()
    {
        if (cueId is not { } id)
        {
            return null;
        }

        if (deck.Cues.FirstOrDefault(cue => cue.Id == id) is not { } cue)
        {
            return "That cue is gone.";
        }

        if (cue.Label != label)
        {
            name = name == ShowMacro.NameFor(deed, label) ? ShowMacro.NameFor(deed, cue.Label) : name;
            label = cue.Label;
        }

        return ShowMacro.WhyNot(deed, label)
            ?? (CueCommand.Named(deck.Cues, label)?.Id == id ? null : $"Another cue here answers to \"{label}\" first, so the macro would reach that one. Give this cue a name of its own.");
    }

    private void DrawFireOrStop()
    {
        if (ImGui.RadioButton("Fire it", deed == MacroDeed.FireCue))
        {
            Become(MacroDeed.FireCue);
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Stop it", deed == MacroDeed.StopCue))
        {
            Become(MacroDeed.StopCue);
        }
    }

    // The name and icon follow what the macro does until the player has chosen their own.
    private void Become(MacroDeed other)
    {
        name = name == ShowMacro.NameFor(deed, label) ? ShowMacro.NameFor(other, label) : name;
        icon = icon == macroIcons.UsualFor(deed) ? macroIcons.UsualFor(other) : icon;
        (deed, outcome) = (other, null);
    }

    private void DrawIcon()
    {
        var side = MathF.Round(ImGui.GetFrameHeight() * 1.5f);
        var corner = ImGui.GetCursorScreenPos();
        if (ImGui.InvisibleButton("chosen", new Vector2(side, side)))
        {
            picker.Open();
        }

        var hovered = ImGui.IsItemHovered();
        Kit.Tip("Click to choose another.");
        var canvas = ImGui.GetWindowDrawList();
        canvas.AddRectFilled(corner, corner + new Vector2(side, side), Palette.Packed(Palette.Raised), Kit.Scaled(3f));
        icons.DrawAt(corner, icon.Icon, side);
        if (hovered)
        {
            canvas.AddRect(corner, corner + new Vector2(side, side), Palette.Packed(Palette.Faded(Palette.Accent, 0.6f)), Kit.Scaled(3f), ImDrawFlags.None, MathF.Max(2f, Kit.Scaled(2f)));
        }

        if (picker.Draw(icon) is { } pick)
        {
            (icon, outcome) = (pick, null);
        }

        ImGui.SameLine();
        using var words = ImRaii.Group();
        ImGui.TextUnformatted(Kit.Fitted(icon.Described, ImGui.GetContentRegionAvail().X));
        Kit.Muted(icon.KeptHow(keeper.IsWanted));
    }

    private void DrawSet()
    {
        if (ImGui.RadioButton("Individual", set == MacroSet.Individual))
        {
            Keep(MacroSet.Individual);
        }

        ImGui.SameLine();
        if (ImGui.RadioButton("Shared", set == MacroSet.Shared))
        {
            Keep(MacroSet.Shared);
        }
    }

    private void Keep(MacroSet with)
    {
        if (set != with)
        {
            (set, outcome) = (with, null);
            ForgetSlots();
        }
    }

    private void DrawSlots(IReadOnlyList<MacroSlot> held)
    {
        var side = MathF.Round(Kit.Scaled(18f));
        var pitch = side + MathF.Round(Kit.Scaled(3f));
        var origin = ImGui.GetCursorScreenPos();
        var canvas = ImGui.GetWindowDrawList();
        for (var index = 0; index < held.Count; index++)
        {
            var corner = origin + new Vector2(index % MacroLimits.SlotsInARow * pitch, index / MacroLimits.SlotsInARow * pitch);
            var far = corner + new Vector2(side, side);
            ImGui.SetCursorScreenPos(corner);
            using var id = ImRaii.PushId(index);
            if (ImGui.InvisibleButton("slot", new Vector2(side, side)))
            {
                (slot, slotIsChosen, outcome) = (index, true, null);
            }

            var hovered = ImGui.IsItemHovered();
            Kit.Tip(held[index].Summary(index));
            canvas.AddRectFilled(corner, far, Palette.Packed(held[index].IsUsed ? Palette.Faded(Palette.Muted, 0.55f) : Palette.Raised), Kit.Scaled(3f));
            canvas.AddRect(
                corner,
                far,
                Palette.Packed(index == slot ? Palette.Accent : hovered ? Palette.Faded(Palette.Accent, 0.6f) : Palette.Border),
                Kit.Scaled(3f),
                ImDrawFlags.None,
                index == slot ? MathF.Max(2f, Kit.Scaled(2f)) : 1f);
        }

        var rows = (held.Count + MacroLimits.SlotsInARow - 1) / MacroLimits.SlotsInARow;
        ImGui.SetCursorScreenPos(origin + new Vector2(0f, rows * pitch));
        ImGui.Dummy(new Vector2(MacroLimits.SlotsInARow * pitch, 0f));
    }

    private void DrawChosenSlot(IReadOnlyList<MacroSlot> held)
    {
        if (slot < 0)
        {
            Kit.Notice(FontAwesomeIcon.InfoCircle, "All slots are full. Choose one to replace.", Palette.Caution);
        }
        else if (held[slot].IsUsed)
        {
            Kit.Notice(FontAwesomeIcon.ExclamationTriangle, $"{held[slot].Summary(slot)}\nWill be replaced.", Palette.Caution);
        }
        else
        {
            Kit.Muted($"No. {slot:00} is free ({held.Count(one => !one.IsUsed)} of {held.Count} free).");
        }
    }

    private void DrawButtons(ShowMacro macro, IReadOnlyList<MacroSlot>? held, string? whyNotThisCue, string? whyNotWrite)
    {
        var whyNot = whyNotThisCue ?? whyNotWrite ?? (held is null ? "The game's macros cannot be read just now." : slot < 0 ? "Choose a slot first." : macro.Name.Length == 0 ? "Give the macro a name." : null);
        var holds = held is not null && slot >= 0 ? held[slot] : MacroSlot.Free;
        if (holds.IsUsed)
        {
            if (Kit.Button("Replace that macro…", "Asks first.", whyNot, whyNot is null ? Palette.Bad : null))
            {
                if (HeldAsShown(holds) is { } all)
                {
                    (replacing, replacingAll) = (holds, all);
                    ImGui.OpenPopup(ReplaceQuestion);
                }
            }
        }
        else if (Kit.Button("Create macro", "Writes it to the chosen slot.", whyNot))
        {
            Write(macro, HeldAsShown(holds));
        }

        if (Confirm.Asked(ReplaceQuestion, replacing.ReplaceQuestion(slot), "Replace it") && whyNot is null)
        {
            Write(macro, replacingAll);
        }

        ImGui.SameLine();
        if (Kit.Button("Copy macro text", "Copies what is written above, to paste into a macro in the game yourself.", whyNotThisCue))
        {
            ImGui.SetClipboardText(macro.Text);
            (outcome, outcomeIsBad) = (icon.IsShownByName
                ? "Copied, icon included. Paste it into User Macros."
                : "Copied. Paste it into User Macros and choose an icon there.", false);
        }

        ImGui.SameLine();
        if (ImGui.Button("Close"))
        {
            ImGui.CloseCurrentPopup();
        }
    }

    // Everything the slot holds now, when that is still what its square showed. Otherwise the player is told to look again.
    private HeldMacro? HeldAsShown(MacroSlot shown)
    {
        var all = macros.Held(set, slot);
        if (all is not null && all.Shown == shown)
        {
            return all;
        }

        slotsReadAt = 0;
        (outcome, outcomeIsBad) = (all is null ? "The game's macros cannot be read just now." : SlotChanged, true);
        return null;
    }

    private void Write(ShowMacro macro, HeldMacro? shown)
    {
        if (shown is null)
        {
            return;
        }

        var whyNot = macros.Write(set, slot, shown, macro, icon.Written(macroIcons.UsualFor(deed).Icon));
        slotsReadAt = 0;
        if (whyNot is null)
        {
            keeper.Wrote(set, slot, macro, icon);
        }

        (outcome, outcomeIsBad) = whyNot is null
            ? ($"Written to {(set == MacroSet.Shared ? "shared" : "individual")} macro No. {slot:00}. Drag it from User Macros onto a hotbar.", false)
            : (whyNot, true);
    }

    private IReadOnlyList<MacroSlot>? Slots()
    {
        var now = Environment.TickCount64;
        if (now - slotsReadAt > RereadSlotsAfterMs)
        {
            (slots, slotsReadAt) = (macros.Read(set), now);
        }

        if (slots is not null && !slotIsChosen)
        {
            (slot, slotIsChosen) = (MacroSlot.FirstFree(slots), true);
        }

        return slots;
    }

    private void ForgetSlots() => (slots, slotsReadAt, slot, slotIsChosen) = (null, 0, -1, false);
}
