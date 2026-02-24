namespace Phantasmagoria.Core.Studio;

// How much of a divided space the first pane takes, whatever size the window has been dragged to.
public static class SplitPane
{
    public static float FirstSize(float available, float wantedFraction, float smallestFirst, float smallestSecond)
    {
        if (available <= 0f || float.IsNaN(available))
        {
            return 0f;
        }

        var fraction = float.IsNaN(wantedFraction) ? 0.5f : Math.Clamp(wantedFraction, 0f, 1f);
        if (available < smallestFirst + smallestSecond)
        {
            return available * smallestFirst / (smallestFirst + smallestSecond);
        }

        return Math.Clamp(available * fraction, smallestFirst, available - smallestSecond);
    }

    public static float FractionAfterDrag(float available, float firstSize, float dragged, float smallestFirst, float smallestSecond)
    {
        if (available <= 0f || available < smallestFirst + smallestSecond)
        {
            return 0.5f;
        }

        return Math.Clamp(firstSize + dragged, smallestFirst, available - smallestSecond) / available;
    }
}
