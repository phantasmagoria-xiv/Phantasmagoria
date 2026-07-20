using Dalamud.Plugin.Services;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Phantasmagoria.Core.Macros;

namespace Phantasmagoria.Interop.Macros;

internal enum MacroSet : uint
{
    Individual = 0,
    Shared = 1,
}

// The player's own macros, read and written through the game's macro module as its User Macros window does.
// Write changes the one slot it is given. ShowAgain changes nothing but the icon of a macro that is still as it was written.
internal sealed unsafe class GameMacros(IPlayerState player, IGameGui gameGui, IPluginLog log)
{
    private const string MacroWindow = "Macro";

    public string? WhyNot
    {
        get
        {
            try
            {
                if (player.ContentId == 0)
                {
                    return "Log in to a character first: macros belong to a character.";
                }

                if (RaptureMacroModule.Instance() == null)
                {
                    return "Phantasmagoria can't reach the game's macros right now.";
                }

                // The window keeps its own copy of the macro being edited and would write it back over ours.
                return gameGui.GetAddonByName(MacroWindow).IsNull ? null : "Close the game's User Macros window first.";
            }
            catch (Exception)
            {
                return "Phantasmagoria can't reach the game's macros right now.";
            }
        }
    }

    public bool WindowIsOpen
    {
        get
        {
            try
            {
                return !gameGui.GetAddonByName(MacroWindow).IsNull;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }

    // The game says whose macros it has in hand: at a login that is the character only once theirs are the ones loaded.
    public bool HoldsTheMacrosOfThisCharacter
    {
        get
        {
            try
            {
                var module = Module();
                return module != null && player.ContentId != 0 && module->CharacterContentId == player.ContentId;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    public HeldMacro? Held(MacroSet set, int slot)
    {
        try
        {
            var module = Module();
            var macro = module == null || !Enum.IsDefined(set) || slot is < 0 or >= MacroLimits.Slots ? null : module->GetMacro((uint)set, (uint)slot);
            return macro == null ? null : Everything(macro);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Gives a macro its remembered icon again and nothing else: the game does not keep the icon, so nothing is saved.
    // Only while the slot still holds the name and every line that was written.
    public bool ShowAgain(RememberedIcon remembered)
    {
        var set = remembered.IsShared ? MacroSet.Shared : MacroSet.Individual;
        if (WhyNot is not null || !HoldsTheMacrosOfThisCharacter || !remembered.IsSound || !remembered.IsLookedAfterBy(player.ContentId))
        {
            return false;
        }

        var module = Module();
        var macro = module == null ? null : module->GetMacro((uint)set, (uint)remembered.Slot);
        if (macro == null || !remembered.IsStill(Everything(macro)))
        {
            return false;
        }

        macro->SetIcon(remembered.Icon);
        ShowOnHotbars(set, remembered.Slot);
        return true;
    }

    public IReadOnlyList<MacroSlot>? Read(MacroSet set)
    {
        try
        {
            var module = Module();
            if (module == null)
            {
                return null;
            }

            var slots = new MacroSlot[MacroLimits.Slots];
            for (var slot = 0; slot < slots.Length; slot++)
            {
                var macro = module->GetMacro((uint)set, (uint)slot);
                if (macro == null)
                {
                    return null;
                }

                slots[slot] = Facts(macro);
            }

            return slots;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Writes the macro into that one slot, and only while the slot still holds the name and every line it held when the player chose it.
    // Answers with why not when nothing was written.
    public string? Write(MacroSet set, int slot, HeldMacro shown, ShowMacro macro, uint icon)
    {
        try
        {
            if (WhyNot is { } whyNot)
            {
                return whyNot;
            }

            if (!Enum.IsDefined(set) || slot is < 0 or >= MacroLimits.Slots || !Fits(macro))
            {
                return "That macro doesn't fit in the game's macro window.";
            }

            var module = Module();
            var written = module == null ? null : module->GetMacro((uint)set, (uint)slot);
            if (written == null)
            {
                return "Phantasmagoria can't reach the game's macros right now.";
            }

            if (!Everything(written).SaysWhat(shown))
            {
                return "That slot changed while you were choosing. Look at it again before writing to it.";
            }

            written->Name.SetString(macro.Name);
            written->SetIcon(icon);
            var lines = written->Lines;
            for (var line = 0; line < lines.Length; line++)
            {
                lines[line].SetString(line < macro.Lines.Count ? macro.Lines[line] : string.Empty);
            }

            module->SetSavePendingFlag(true, (uint)set);
            ShowOnHotbars(set, slot);
            return Facts(written) == new MacroSlot(macro.Name, macro.Lines[0]) ? null : "The game didn't keep the macro as written. Check that slot in the User Macros window.";
        }
        catch (Exception failure)
        {
            log.Error(failure, "Could not write a macro");
            return "Couldn't write the macro. The details are in the plugin log (/xllog).";
        }
    }

    // A hotbar that already holds this slot's macro keeps showing the old name and icon until it is asked to look again.
    private void ShowOnHotbars(MacroSet set, int slot)
    {
        try
        {
            var hotbars = RaptureHotbarModule.Instance();
            if (hotbars != null)
            {
                hotbars->ReloadMacroSlots((byte)set, (byte)slot);
            }
        }
        catch (Exception failure)
        {
            log.Warning(failure, "Could not show the new macro on the hotbars");
        }
    }

    private static RaptureMacroModule* Module() => ThreadSafety.IsMainThread ? RaptureMacroModule.Instance() : null;

    private static bool Fits(ShowMacro macro) =>
        macro.Name.Length > 0
        && macro.Name == ShowMacro.TidiedName(macro.Name)
        && macro.Lines.Count is > 0 and <= MacroLimits.Lines
        && macro.Lines.All(line => line.Length is > 0 and <= MacroLimits.LineLength && !line.Contains('\n') && !line.Contains('\r'));

    private static HeldMacro Everything(RaptureMacroModule.Macro* macro)
    {
        var lines = macro->Lines;
        var read = new string[lines.Length];
        for (var line = 0; line < read.Length; line++)
        {
            read[line] = lines[line].ToString();
        }

        return new HeldMacro(macro->Name.ToString(), read, macro->IconId);
    }

    private static MacroSlot Facts(RaptureMacroModule.Macro* macro)
    {
        var firstLine = string.Empty;
        var lines = macro->Lines;
        for (var line = 0; line < lines.Length && firstLine.Length == 0; line++)
        {
            firstLine = lines[line].ToString();
        }

        return new MacroSlot(macro->Name.ToString(), firstLine);
    }
}
