namespace Phantasmagoria.Core.Onboarding;

public enum SetupStep
{
    Link,
    Character,
    Choices,
    Storage,
    Done,
}

public enum StepStanding
{
    Ahead,
    Current,
    Complete,
    Missing,
}

// Whether to show setup without being asked: at once, not at all, or not until Lantern has said whether this character is added.
public enum SetupOffer
{
    Open,
    Wait,
    Leave,
}

// What setup can see of the player's standing with Lantern. Null is what Lantern has not answered yet.
// A linked device says the account is verified: a link is approved only with the character being played, or for an account verified on the Lodestone.
public sealed record SetupFacts(bool IsLinked, bool? CharacterIsAdded)
{
    public static readonly SetupFacts Unlinked = new(false, null);

    public bool HasTheEssentials => IsLinked && CharacterIsAdded == true;
}

// Kept on this computer: whether setup was finished, and the game session it was last put off in.
public sealed record SetupRecord(bool IsFinished = false, string? PutOffDuring = null);

// Only linking and the character can be left undone: the choices already have a safe answer.
public static class SetupGuide
{
    public static readonly IReadOnlyList<SetupStep> Steps = Enum.GetValues<SetupStep>();

    public static bool IsComplete(SetupStep step, SetupFacts facts) => step switch
    {
        SetupStep.Link => facts.IsLinked,
        SetupStep.Character => facts.HasTheEssentials,
        _ => true,
    };

    public static IReadOnlyList<SetupStep> Missing(SetupFacts facts) => [.. Steps.Where(step => !IsComplete(step, facts))];

    // Whatever is already done is passed over. A first run then stops at the choices, a return at the summary.
    public static SetupStep StartingStep(SetupRecord record, SetupFacts facts) =>
        Missing(facts) is [var undone, ..] ? undone : record.IsFinished ? SetupStep.Done : SetupStep.Choices;

    public static StepStanding StandingOf(SetupStep step, SetupStep current, SetupFacts facts)
    {
        if (step == current)
        {
            return StepStanding.Current;
        }

        if (step > current)
        {
            return StepStanding.Ahead;
        }

        return IsComplete(step, facts) ? StepStanding.Complete : StepStanding.Missing;
    }

    public static SetupStep After(SetupStep step, SetupFacts facts)
    {
        var next = step == SetupStep.Done ? step : step + 1;
        return next == SetupStep.Character && IsComplete(next, facts) ? SetupStep.Choices : next;
    }

    public static SetupStep Before(SetupStep step) => step == SetupStep.Link ? step : step - 1;

    // A step moves on by itself the moment what it waits for comes true, never because it already was.
    public static SetupStep Following(SetupStep step, SetupFacts was, SetupFacts now) =>
        !IsComplete(step, was) && IsComplete(step, now) ? After(step, now) : step;

    // Someone who linked and added this character before setup existed has nothing to be walked through.
    public static SetupOffer Offer(SetupRecord record, SetupFacts facts, string gameSession)
    {
        if (record.IsFinished || record.PutOffDuring == gameSession)
        {
            return SetupOffer.Leave;
        }

        if (!facts.IsLinked)
        {
            return SetupOffer.Open;
        }

        return facts.CharacterIsAdded switch
        {
            true => SetupOffer.Leave,
            false => SetupOffer.Open,
            null => SetupOffer.Wait,
        };
    }

    // Setup is finished once the essentials are done. Left before then, it is only put off for the rest of this game session.
    public static SetupRecord AfterLeaving(SetupRecord record, SetupFacts facts, string gameSession)
    {
        if (record.IsFinished)
        {
            return record;
        }

        return facts.HasTheEssentials ? new SetupRecord(IsFinished: true) : record with { PutOffDuring = gameSession };
    }

    // The quiet nudge shown elsewhere while setup is unfinished. Silent until Lantern has answered.
    public static string? Reminder(SetupRecord record, SetupFacts facts)
    {
        if (record.IsFinished)
        {
            return null;
        }

        if (!facts.IsLinked)
        {
            return "Setup isn't finished: this device isn't linked yet.";
        }

        return facts.CharacterIsAdded == false ? "Setup isn't finished: this character isn't added to your account yet." : null;
    }
}
