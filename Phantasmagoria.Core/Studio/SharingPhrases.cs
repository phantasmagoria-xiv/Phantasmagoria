using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Core.Studio;

// The words for where a shared stage stands, said the same way wherever they are shown.
public static class SharingPhrases
{
    public static string Standing(SharedStage stage, Standing standing, bool isBusy, bool isEditingLive, long latestOnLantern)
    {
        var what = stage.StageName == "yard" ? "The yard" : "This room";
        if (isBusy)
        {
            return $"{what} of {stage.VenueName}: asking Lantern…";
        }

        return (standing, stage.MayPublish) switch
        {
            (Lantern.Standing.InStep, _) when isEditingLive => $"{what} of {stage.VenueName} is live: everyone here sees your changes as you make them.",
            (Lantern.Standing.InStep, _) => $"{what} of {stage.VenueName} shows the published version, revision {latestOnLantern}.",
            (Lantern.Standing.NeverPublished, true) => $"{what} of {stage.VenueName} hasn't been published. Members see nothing here yet.",
            (Lantern.Standing.NeverPublished, false) => $"The hosts of {stage.VenueName} haven't published anything here yet.",
            (Lantern.Standing.UnpublishedChanges, true) => $"You have changes here that members of {stage.TroupeName} can't see yet.",
            (Lantern.Standing.UnpublishedChanges, false) => "You've changed this scene for yourself only. The hosts' version comes back when they publish again.",
            (Lantern.Standing.NewerOnLantern, _) => $"Revision {latestOnLantern} was published while you had unpublished changes of your own.",
            _ => string.Empty,
        };
    }

    public static string InBrief(Standing standing, bool isEditingLive, long latestOnLantern) => standing switch
    {
        Lantern.Standing.InStep when isEditingLive => $"Editing live · revision {latestOnLantern}",
        Lantern.Standing.InStep => $"Published · revision {latestOnLantern}",
        Lantern.Standing.NeverPublished => "Never published",
        Lantern.Standing.UnpublishedChanges => "Unpublished changes",
        Lantern.Standing.NewerOnLantern => $"Revision {latestOnLantern} is newer than yours",
        _ => string.Empty,
    };

    // What the group sees of this stage, for the studio's status bar.
    public static string WhoSees(Standing standing, bool isEditingLive, bool mayPublish, long latestOnLantern) => (standing, mayPublish) switch
    {
        (Lantern.Standing.InStep, _) when isEditingLive => "Guests see your changes live",
        (Lantern.Standing.InStep, _) => $"Guests see revision {latestOnLantern}, same as you",
        (Lantern.Standing.NeverPublished, true) => "Not published: guests see nothing yet",
        (Lantern.Standing.NeverPublished, false) => "The hosts haven't published here yet",
        (Lantern.Standing.UnpublishedChanges, true) => $"Not published: guests still see revision {latestOnLantern}",
        (Lantern.Standing.UnpublishedChanges, false) => "Only you see your changes",
        (Lantern.Standing.NewerOnLantern, _) => $"Revision {latestOnLantern} was published since: yours is older",
        _ => string.Empty,
    };

    public static string LiveLine(bool isLive, bool mayPublish, int? audience)
    {
        if (!isLive)
        {
            return "Not connected to Lantern right now. Changes come through once the connection is back.";
        }

        return mayPublish ? $"Connected live.{Watching(audience)}" : "Connected live: the hosts' changes appear as they make them.";
    }

    public static string Audience(int? audience) => audience switch
    {
        null => "Viewer count unknown",
        1 => "Only you are here",
        var people => $"{people} people here",
    };

    // The few words on the studio's live pill.
    public static string LivePill(bool isShared, bool isLive, bool mayPublish, int? audience)
    {
        if (!isShared)
        {
            return "Local only";
        }

        if (!isLive)
        {
            return "Offline";
        }

        return (mayPublish, audience) switch
        {
            (false, _) or (_, null) => "Live",
            (_, 1) => "Live · only you",
            (_, var people) => $"Live · {people - 1} watching",
        };
    }

    public static string? PublishLabel(SharedStage stage, Standing standing, bool sceneIsEmpty)
    {
        var hasSomethingToPublish = standing != Lantern.Standing.NeverPublished || !sceneIsEmpty;
        if (!stage.MayPublish || standing == Lantern.Standing.InStep || !hasSomethingToPublish)
        {
            return null;
        }

        return standing == Lantern.Standing.NewerOnLantern ? "Publish mine instead" : $"Publish to {stage.TroupeName}";
    }

    public static bool MayReturnToThePublishedVersion(Standing standing) =>
        standing is Lantern.Standing.UnpublishedChanges or Lantern.Standing.NewerOnLantern;

    public static string RoleName(string role) => role switch
    {
        "owner" => "Owner",
        "projectionist" => "Editor",
        "member" => "Member",
        _ => role,
    };

    private static string Watching(int? audience) => audience switch
    {
        null => string.Empty,
        1 => " Only you here.",
        var people => $" {people} people here.",
    };
}
