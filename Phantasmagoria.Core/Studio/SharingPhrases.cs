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
            (Lantern.Standing.InStep, _) when isEditingLive => $"{what} of {stage.VenueName} is live: everyone here sees your changes.",
            (Lantern.Standing.InStep, _) => $"{what} of {stage.VenueName} shows revision {latestOnLantern}.",
            (Lantern.Standing.NeverPublished, true) => $"{what} of {stage.VenueName} isn't published: members see nothing yet.",
            (Lantern.Standing.NeverPublished, false) => $"The hosts of {stage.VenueName} haven't published anything here yet.",
            (Lantern.Standing.UnpublishedChanges, true) => $"Unpublished changes: {stage.TroupeName} can't see them yet.",
            (Lantern.Standing.UnpublishedChanges, false) => "Only you see your changes, until the hosts publish again.",
            (Lantern.Standing.NewerOnLantern, _) => $"Revision {latestOnLantern} was published over your unpublished changes.",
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
        (Lantern.Standing.NewerOnLantern, _) => $"Revision {latestOnLantern} is newer than yours",
        _ => string.Empty,
    };

    public static string LiveLine(bool isLive, bool mayPublish, int? audience)
    {
        if (!isLive)
        {
            return "Not connected to Lantern. Changes sync on reconnect.";
        }

        return mayPublish ? $"Connected live.{Watching(audience)}" : "Connected live: you see the hosts' changes as made.";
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
        "moderator" => "Moderator",
        "projectionist" => "Editor",
        "member" => "Member",
        _ => role,
    };

    // Someone's own house is named for whose it is, since a role there says nothing anyone can act on.
    public static string GroupName(TroupeMembership troupe) => troupe switch
    {
        { IsOwnHouse: true } => "Your own house (for pairs)",
        { Personal: true } => $"{troupe.Name} house (paired)",
        _ => troupe.Name,
    };

    private static string Watching(int? audience) => audience switch
    {
        null => string.Empty,
        1 => " Only you here.",
        var people => $" {people} people here.",
    };
}
