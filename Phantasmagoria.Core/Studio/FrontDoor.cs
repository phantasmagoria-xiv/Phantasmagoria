using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Studio;

public enum Door
{
    Studio,
    Playbill,
    Settings,
}

// Which window opens when the player asks for Phantasmagoria without saying which. Only someone who may dress a venue is shown the studio.
public static class FrontDoor
{
    public static bool MayDressAVenue(Me? me) => me is not null && me.Troupes.Any(troupe => troupe.MayRegisterVenues);

    public static Door For(Me? me, Visit? visit)
    {
        if (MayDressAVenue(me))
        {
            return Door.Studio;
        }

        return visit is not null || me is not null ? Door.Playbill : Door.Settings;
    }
}
