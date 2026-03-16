namespace Phantasmagoria.Core.Studio;

public readonly record struct Snapping(bool IsOn, float MoveStep, float TurnDegrees, float ScaleStep)
{
    public static readonly Snapping Default = new(false, 0.25f, 15f, 0.1f);

    public static readonly IReadOnlyList<float> MoveSteps = [0.05f, 0.1f, 0.25f, 0.5f, 1f];
    public static readonly IReadOnlyList<float> TurnSteps = [5f, 15f, 30f, 45f, 90f];
    public static readonly IReadOnlyList<float> ScaleSteps = [0.05f, 0.1f, 0.25f, 0.5f];

    public Snapping Sound() => new(
        IsOn,
        NearestOf(MoveSteps, MoveStep),
        NearestOf(TurnSteps, TurnDegrees),
        NearestOf(ScaleSteps, ScaleStep));

    private static float NearestOf(IReadOnlyList<float> steps, float wanted) =>
        float.IsNaN(wanted) ? steps[0] : steps.MinBy(step => MathF.Abs(step - wanted));
}
