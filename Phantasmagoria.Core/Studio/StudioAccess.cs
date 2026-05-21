using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Studio;

// What the studio may show of the stage the player stands on. A venue's shared stage is its hosts' work: someone who
// cannot edit it is shown none of it, so its staging cannot be read or copied out. A stage that is not shared is the
// player's own and always open.
public static class StudioAccess
{
    public static bool IsClosedTo(SharedStage? stage) => stage is { MayPublish: false };

    public static string ClosedNotice(SharedStage stage) => $"Only the hosts of {stage.VenueName} can edit here.";

    // What the editor may hold where the player stands. Closed is decided by the venue here and the right to edit it,
    // never by having joined: a guest who has not joined, or has left, holds nothing of the hosts' scene.
    public static Holding HoldingAt(SharedStage? venueHere, bool hasJoined) =>
        !IsClosedTo(venueHere) ? Holding.ThePlayersOwnScene
        : hasJoined ? Holding.TheVenuesShow
        : Holding.Nothing;

    // Only the player's own scene is ever written to this computer.
    public static bool IsKeptOnThisComputer(Holding holding) => holding == Holding.ThePlayersOwnScene;

    // What the editor does when what it may hold changes, on the stage it already had open or on one just arrived at.
    public static Handover HandoverTo(Holding before, Holding now, bool mayNowEditTheVenue) => (before, now) switch
    {
        _ when before == now => Handover.Nothing,
        (Holding.ThePlayersOwnScene, _) => Handover.EmptyAndForgetWhatTheVenueLeft,
        (_, Holding.Nothing) => Handover.Empty,
        (_, Holding.ThePlayersOwnScene) => mayNowEditTheVenue ? Handover.KeepAsThePlayersOwn : Handover.ReopenThePlayersOwn,
        _ => Handover.Nothing,
    };
}

public enum Holding
{
    ThePlayersOwnScene,
    TheVenuesShow,
    Nothing,
}

public enum Handover
{
    Nothing,
    Empty,
    EmptyAndForgetWhatTheVenueLeft,
    ReopenThePlayersOwn,
    KeepAsThePlayersOwn,
}
