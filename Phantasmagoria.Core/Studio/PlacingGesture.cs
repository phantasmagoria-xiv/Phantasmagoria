using System.Numerics;

namespace Phantasmagoria.Core.Studio;

public enum PlacingStep
{
    Nothing,
    Place,
    PlaceAndStop,
    Stop,
}

public readonly record struct PlacingInput(
    Vector2 Pointer,
    bool LeftIsDown,
    bool RightIsDown,
    bool IsOverAWindow,
    bool KeepPlacing,
    bool Escape,
    float WheelNotches = 0f);

// What the mouse means while something is armed to be placed. A click is a press and a release in nearly the same
// spot, begun over the world: a left click places, and stops unless more are wanted. A right click or Escape stops
// without placing. Dragging, which turns the game's camera, is neither. The wheel turns what is about to be placed.
public sealed class PlacingGesture
{
    public const float FurthestDragThatIsStillAClick = 6f;

    private Vector2? leftPressedAt;
    private Vector2? rightPressedAt;
    private bool? leftWasDown;
    private bool rightWasDown;

    public float HeadingDegrees { get; private set; }

    // A button held as placing begins is not a press. The heading is kept, so the next thing placed faces the same way.
    public void Begin() => (leftPressedAt, rightPressedAt, leftWasDown) = (null, null, null);

    public PlacingStep Follow(in PlacingInput input, float turnStepDegrees)
    {
        if (leftWasDown is not { } leftWas)
        {
            (leftWasDown, rightWasDown) = (input.LeftIsDown, input.RightIsDown);
            return input.Escape ? PlacingStep.Stop : PlacingStep.Nothing;
        }

        var leftClicked = Clicked(input.LeftIsDown, leftWas, input, ref leftPressedAt);
        var rightClicked = Clicked(input.RightIsDown, rightWasDown, input, ref rightPressedAt);
        (leftWasDown, rightWasDown) = (input.LeftIsDown, input.RightIsDown);

        if (input.Escape || rightClicked)
        {
            return PlacingStep.Stop;
        }

        if (input.WheelNotches != 0f && !input.IsOverAWindow)
        {
            Turn(input.WheelNotches * turnStepDegrees);
        }

        return leftClicked ? input.KeepPlacing ? PlacingStep.Place : PlacingStep.PlaceAndStop : PlacingStep.Nothing;
    }

    public void Turn(float degrees)
    {
        var turned = (HeadingDegrees + degrees) % 360f;
        HeadingDegrees = float.IsFinite(turned) ? turned < 0f ? turned + 360f : turned : 0f;
    }

    private static bool Clicked(bool isDown, bool wasDown, in PlacingInput input, ref Vector2? pressedAt)
    {
        if (input.IsOverAWindow)
        {
            pressedAt = null;
            return false;
        }

        if (isDown && !wasDown)
        {
            pressedAt = input.Pointer;
        }

        if (isDown || !wasDown || pressedAt is not { } pressed)
        {
            return false;
        }

        pressedAt = null;
        return Vector2.Distance(pressed, input.Pointer) <= FurthestDragThatIsStillAClick;
    }
}
