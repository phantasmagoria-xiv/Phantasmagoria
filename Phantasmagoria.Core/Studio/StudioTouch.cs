namespace Phantasmagoria.Core.Studio;

// Whether the Studio was the last thing the player touched. With no window to hold focus, a bare key such as Delete is
// the Studio's only then: a click the game took, or ten seconds without touching the Studio, hands the keyboard back.
public sealed class StudioTouch
{
    public const long LapsesAfterMs = 10_000;

    private long? touchedAt;

    public void Follow(bool theStudioWasTouched, bool theGameWasClicked, long nowMs)
    {
        if (theStudioWasTouched)
        {
            touchedAt = nowMs;
        }
        else if (theGameWasClicked)
        {
            touchedAt = null;
        }
    }

    public bool IsFresh(long nowMs) => touchedAt is { } at && nowMs - at <= LapsesAfterMs;
}

public enum EscapeStep
{
    Nothing,
    ClearTheSelection,
    CloseTheDrawer,
}

// What Esc does in World-first once nothing smaller took it: one step a press, the selection before a drawer.
// It never closes the Studio there: with no window in front, Esc is the game's key for a dozen things.
public static class EscapeLadder
{
    public static EscapeStep Next(bool somethingSmallerTookIt, bool somethingIsSelected, bool aDrawerWouldClose) =>
        somethingSmallerTookIt ? EscapeStep.Nothing
        : somethingIsSelected ? EscapeStep.ClearTheSelection
        : aDrawerWouldClose ? EscapeStep.CloseTheDrawer
        : EscapeStep.Nothing;
}
