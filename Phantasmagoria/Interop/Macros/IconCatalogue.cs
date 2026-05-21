using System.Collections.Immutable;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Macros;
using GameAction = Lumina.Excel.Sheets.Action;

namespace Phantasmagoria.Interop.Macros;

// Every icon of the game that has a name, shelf by shelf. A shelf is read from the game's sheets the first time it is
// asked for, away from the drawing, and is not there to be had until that is done.
internal sealed class IconCatalogue(IDataManager data, MacroIcons macroIcons, IPluginLog log)
{
    private const uint BlueMage = 36;
    private const string SharedByJobs = "Shared";
    private const string Crafting = "Crafting";
    private const string Pvp = "PvP";

    private readonly Dictionary<IconShelf, Task<Shelf>> shelves = [];

    public Shelf? Of(IconShelf shelf)
    {
        if (!shelves.TryGetValue(shelf, out var reading))
        {
            reading = Task.Run(() => Read(shelf));
            shelves[shelf] = reading;
        }

        return reading.IsCompletedSuccessfully ? reading.Result : null;
    }

    private Shelf Read(IconShelf shelf)
    {
        try
        {
            var choices = IconShelves.Shelved(Choices(shelf).Where(choice => shelf == IconShelf.Macro || choice.Pick.Name.Length > 0));
            return new Shelf(choices, IconShelves.Groups(choices));
        }
        catch (Exception failure)
        {
            log.Warning(failure, "Could not read the icons of {Shelf}", shelf);
            return Shelf.Empty;
        }
    }

    private IEnumerable<IconChoice> Choices(IconShelf shelf) => shelf switch
    {
        IconShelf.Macro => macroIcons.All.Select(icon => new IconChoice(new MacroIconPick(MacroIconKind.Macro, icon))),
        IconShelf.Actions => Actions(),
        IconShelf.GeneralActions => data.GetExcelSheet<GeneralAction>().Select(row => Named(MacroIconKind.GeneralAction, row.Icon, row.Name.ExtractText())),
        IconShelf.Emotes => data.GetExcelSheet<Emote>().Select(row => Named(MacroIconKind.Emote, row.Icon, row.Name.ExtractText())),
        IconShelf.Items => data.GetExcelSheet<Item>().Select(row => Named(MacroIconKind.Item, row.Icon, row.Name.ExtractText())),
        IconShelf.Mounts => data.GetExcelSheet<Mount>().Select(row => Named(MacroIconKind.Mount, row.Icon, row.Singular.ExtractText())),
        IconShelf.Minions => data.GetExcelSheet<Companion>().Select(row => Named(MacroIconKind.Minion, row.Icon, row.Singular.ExtractText())),
        IconShelf.StatusEffects => data.GetExcelSheet<Status>().Select(row => Named(MacroIconKind.Status, row.Icon, row.Name.ExtractText())),
        _ => [],
    };

    private IEnumerable<IconChoice> Actions()
    {
        var learned = data.GetExcelSheet<GameAction>()
            .Where(row => row.IsPlayerAction)
            .Select(row => Named(
                row.IsPvP ? MacroIconKind.PvpAction : row.ClassJob.RowId == BlueMage ? MacroIconKind.BlueAction : MacroIconKind.Action,
                row.Icon,
                row.Name.ExtractText(),
                row.IsPvP ? Pvp : row.ClassJob.ValueNullable is { RowId: > 0 } job ? job.Abbreviation.ExtractText() : SharedByJobs));
        var crafted = data.GetExcelSheet<CraftAction>()
            .Select(row => Named(MacroIconKind.Action, row.Icon, row.Name.ExtractText(), Crafting));
        return learned.Concat(crafted);
    }

    private static IconChoice Named(MacroIconKind kind, long icon, string name, string group = "") =>
        new(new MacroIconPick(kind, icon is > 0 and <= uint.MaxValue ? (uint)icon : 0, name), group);
}

internal sealed record Shelf(ImmutableArray<IconChoice> Choices, ImmutableArray<string> Groups)
{
    public static readonly Shelf Empty = new([], []);
}
