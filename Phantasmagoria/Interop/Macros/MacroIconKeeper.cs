using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Macros;
using Phantasmagoria.Storage;

namespace Phantasmagoria.Interop.Macros;

// Sets again the icons the game does not keep, on macros that are still exactly as Phantasmagoria wrote them.
// It looks after each login and each time the game's User Macros window closes, and never changes a name or a line.
internal sealed class MacroIconKeeper(GameMacros macros, MacroIcons icons, RememberedIconStore store, IPlayerState player, IPluginLog log)
{
    private ulong lookingAfter;
    private bool wasWanted;
    private bool windowWasOpen;
    private long lookedAt;
    private long? lookingSince;
    private long? macrosHeldSince;
    private bool hasFailed;

    public bool IsWanted
    {
        get => store.Book.SetAgainAtLogin;
        set => store.Keep(store.Book with { SetAgainAtLogin = value });
    }

    public IReadOnlyList<RememberedIcon> Remembered => store.Book.Sound;

    public ulong Playing => player.ContentId;

    public void Wrote(MacroSet set, int slot, ShowMacro macro, MacroIconPick icon) =>
        store.Keep(store.Book.AfterWriting(player.ContentId, set == MacroSet.Shared, slot, macro, icon));

    public void Forget(RememberedIcon macro) => store.Keep(store.Book.Forgetting(macro));

    public void ForgetAll() => store.Keep(store.Book.ForgettingAll());

    // Called on every tick of the game, on its main thread.
    public void Look()
    {
        var now = Environment.TickCount64;
        if (now - lookedAt < IconWatch.LookEveryMs)
        {
            return;
        }

        lookedAt = now;
        try
        {
            LookAt(now);
        }
        catch (Exception failure)
        {
            lookingSince = null;
            if (!hasFailed)
            {
                log.Error(failure, "Could not set macro icons again");
            }

            hasFailed = true;
        }
    }

    private void LookAt(long now)
    {
        var playing = player.ContentId;
        var wanted = IsWanted;
        var windowIsOpen = playing != 0 && wanted && macros.WindowIsOpen;
        if (playing != lookingAfter)
        {
            (lookingAfter, macrosHeldSince, lookingSince) = (playing, null, now);
        }
        else if ((wanted && !wasWanted) || (windowWasOpen && !windowIsOpen))
        {
            lookingSince = now;
        }

        (wasWanted, windowWasOpen) = (wanted, windowIsOpen);
        if (lookingSince is not { } since || windowIsOpen)
        {
            return;
        }

        var remembered = wanted ? store.Book.LookedAfterBy(playing).ToList() : [];
        if (remembered.Count == 0)
        {
            lookingSince = null;
            return;
        }

        if (IconWatch.HasGivenUp(since, now))
        {
            lookingSince = null;
            log.Debug("Stopped looking at macro icons before every one of them was settled");
            return;
        }

        if (!macros.HoldsTheMacrosOfThisCharacter)
        {
            macrosHeldSince = null;
            return;
        }

        macrosHeldSince ??= now;
        var believesAChange = IconWatch.BelievesAChange(macrosHeldSince, now);
        var isLastLook = IconWatch.HasLookedLongEnough(since, macrosHeldSince, now);
        var book = store.Book;
        var undecided = false;
        foreach (var macro in remembered)
        {
            var held = macros.Held(macro.IsShared ? MacroSet.Shared : MacroSet.Individual, macro.Slot);
            switch (held is null ? (IconFate?)null : macro.FateOf(held, icons.IsChosenInTheGame(held.Icon)))
            {
                case IconFate.ToSetAgain:
                    undecided |= !macros.ShowAgain(macro);
                    break;
                case IconFate.StillShown when isLastLook:
                    macros.ShowAgain(macro);
                    break;
                case IconFate.StillShown:
                    break;
                case IconFate.NoLongerOurs when believesAChange:
                    book = book.Forgetting(macro);
                    break;
                default:
                    undecided = true;
                    break;
            }
        }

        store.Keep(book);
        if (isLastLook && !undecided)
        {
            lookingSince = null;
        }
    }
}
