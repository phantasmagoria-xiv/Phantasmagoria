using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Studio;

// What the studio may show of the stage the player stands on. A venue's shared stage is its hosts' work: someone who
// cannot edit it is shown none of it, so its staging cannot be read or copied out. A stage that is not shared is the
// player's own and always open.
public static class StudioAccess
{
    public static bool IsClosedTo(SharedStage? stage) => stage is { MayPublish: false };

    public static string ClosedNotice(SharedStage stage) => $"This is {stage.VenueName}'s stage. Only its hosts can open it in the Studio.";
}
