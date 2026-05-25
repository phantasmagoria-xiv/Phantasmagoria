using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Phantasmagoria.Core.Macros;

namespace Phantasmagoria.Interop.Macros;

// The icons the game's own macro window offers, which are the ones the game keeps with a macro.
internal sealed class MacroIcons
{
    private const uint Play = 66327;
    private const uint Square = 66307;
    private const uint Cross = 66308;
    private const uint LightBulb = 66318;
    private const uint Turn = 66329;

    private readonly Lazy<IReadOnlyList<uint>> all;

    public MacroIcons(IDataManager data)
    {
        all = new Lazy<IReadOnlyList<uint>>(() =>
        {
            try
            {
                return [.. data.GetExcelSheet<MacroIcon>().Where(row => row.Icon > 0).Select(row => (uint)row.Icon).Distinct()];
            }
            catch (Exception)
            {
                return [];
            }
        });
    }

    public IReadOnlyList<uint> All => all.Value;

    // The first of the game's macro icons is the plain one every macro starts with and goes back to.
    public bool IsChosenInTheGame(uint icon) => All.Count > 0 && icon != All[0] && All.Contains(icon);

    public MacroIconPick UsualFor(MacroDeed deed)
    {
        var wanted = deed switch
        {
            MacroDeed.FireCue => Play,
            MacroDeed.StopCue => Square,
            MacroDeed.Blackout => LightBulb,
            MacroDeed.StopAll => Cross,
            _ => Turn,
        };
        return new MacroIconPick(MacroIconKind.Macro, All.Contains(wanted) ? wanted : All.Count > 0 ? All[0] : 0);
    }
}
