namespace Phantasmagoria.Core.Onboarding;

public enum SetupStep
{
    Welcome,
    Link,
    Character,
    Consent,
    Hosting,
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
public sealed record SetupFacts(bool IsLinked, bool? IsVerified, bool? CharacterIsAdded)
{
    public static readonly SetupFacts Unlinked = new(false, null, null);
}

// Kept on this computer: once setup was finished or put off, it is not shown again unless asked for.
public sealed record SetupRecord(bool IsFinished = false);

// Only linking and the character can be left undone: the other steps are things to read or choices that already have a safe answer.
public static class SetupGuide
{
    public static readonly IReadOnlyList<SetupStep> Steps = Enum.GetValues<SetupStep>();

    public static bool IsComplete(SetupStep step, SetupFacts facts) => step switch
    {
        SetupStep.Link => facts.IsLinked,
        SetupStep.Character => facts is { IsLinked: true, IsVerified: true, CharacterIsAdded: true },
        _ => true,
    };

    public static IReadOnlyList<SetupStep> Missing(SetupFacts facts) => [.. Steps.Where(step => !IsComplete(step, facts))];

    public static SetupStep FirstIncomplete(SetupFacts facts) => Missing(facts) is [var first, ..] ? first : SetupStep.Done;

    // A first run starts at the welcome; someone coming back is taken to what is still undone.
    public static SetupStep StartingStep(SetupRecord record, SetupFacts facts) =>
        record.IsFinished && FirstIncomplete(facts) is var undone and not SetupStep.Done ? undone : SetupStep.Welcome;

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

    public static SetupStep After(SetupStep step) => step == SetupStep.Done ? step : step + 1;

    public static SetupStep Before(SetupStep step) => step == SetupStep.Welcome ? step : step - 1;

    // Someone who linked and added this character before setup existed has nothing to be walked through.
    public static SetupOffer Offer(SetupRecord record, SetupFacts facts)
    {
        if (record.IsFinished)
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
}
