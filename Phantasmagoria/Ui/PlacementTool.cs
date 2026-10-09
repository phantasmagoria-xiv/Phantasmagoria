using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Ui;

// Puts down what is armed where the pointer meets the world. A left click places one and stops, and Shift keeps it
// armed for more. A right click or Esc stops. Ctrl with the mouse wheel turns what is about to be placed.
internal sealed partial class PlacementTool(IGameGui gameGui)
{
    public const string HowToStop = "Shift+click to keep placing · Ctrl+scroll to turn · right-click or Esc to stop";

    private const float MarkerRadius = 12f;
    private const float HeadingLength = 0.7f;
    private const float DegreesPerRadian = 180f / MathF.PI;
    private const ImGuiWindowFlags WheelCatcher =
        ImGuiWindowFlags.NoDecoration
        | ImGuiWindowFlags.NoBackground
        | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing
        | ImGuiWindowFlags.NoBringToFrontOnFocus
        | ImGuiWindowFlags.NoNav;

    private static readonly uint MarkerColour = ImGui.GetColorU32(new Vector4(0.4f, 1f, 0.6f, 1f));

    private readonly PlacingGesture gesture = new();
    private object? owner;
    private Action<Vector3, float>? place;
    private Action<Vector3?, float>? hover;
    private bool swallowsEscape;

    public bool IsArmed => place is not null;

    public string Label { get; private set; } = string.Empty;

    // Where the placing banner and the pieces of World-first were drawn this frame: a click there is meant for them,
    // even before ImGui knows the pointer is over one.
    private readonly List<(Vector2 Min, Vector2 Max)> keptClear = [];
    private int keptClearInFrame = -1;

    public void KeepClearOf((Vector2 Min, Vector2 Max) rect)
    {
        ForgetWhatWasKeptClearBefore();
        keptClear.Add(rect);
    }

    private void ForgetWhatWasKeptClearBefore()
    {
        var frame = ImGui.GetFrameCount();
        if (keptClearInFrame != frame)
        {
            keptClear.Clear();
            keptClearInFrame = frame;
        }
    }

    private bool IsKeptClear(Vector2 point)
    {
        ForgetWhatWasKeptClearBefore();
        foreach (var (min, max) in keptClear)
        {
            if (point.X >= min.X && point.Y >= min.Y && point.X <= max.X && point.Y <= max.Y)
            {
                return true;
            }
        }

        return false;
    }

    // Esc that stopped the placing must not also close the studio, for as long as the key stays down.
    public bool HoldsEscape => IsArmed || swallowsEscape;

    public bool IsArmedBy(object candidate) => ReferenceEquals(owner, candidate);

    // The heading handed to placeAt is in degrees about the vertical axis. hoverAt hears each frame where a click would
    // place, and null once there is nowhere to place or the placing stops.
    public void Arm(object newOwner, string what, Action<Vector3, float> placeAt, Action<Vector3?, float>? hoverAt = null)
    {
        hover?.Invoke(null, 0f);
        (owner, Label, place, hover) = (newOwner, what, placeAt, hoverAt);
        gesture.Begin();
    }

    public void Disarm()
    {
        hover?.Invoke(null, 0f);
        (owner, place, hover) = (null, null, null);
    }

    public Vector3? WorldUnder(Vector2 screenPoint) =>
        gameGui.ScreenToWorld(screenPoint, out var world) ? world : null;

    public void Draw(float turnStepDegrees)
    {
        var escapeIsDown = IsDown(EscapeKey);
        swallowsEscape &= escapeIsDown;
        if (place is null)
        {
            return;
        }

        var io = ImGui.GetIO();
        var pointer = ImGui.GetMousePos();
        var (overAWindow, wheel) = io.KeyCtrl ? CatchTheWheel(io) : (io.WantCaptureMouse, 0f);
        overAWindow |= IsKeptClear(pointer);
        var step = gesture.Follow(
            new PlacingInput(pointer, IsDown(LeftMouseButton), IsDown(RightMouseButton), overAWindow, io.KeyShift, escapeIsDown || ImGui.IsKeyPressed(ImGuiKey.Escape), wheel),
            turnStepDegrees);
        if (step == PlacingStep.Stop)
        {
            swallowsEscape = escapeIsDown;
            Disarm();
            return;
        }

        if (overAWindow || WorldUnder(pointer) is not { } target)
        {
            hover?.Invoke(null, 0f);
            return;
        }

        hover?.Invoke(target, gesture.HeadingDegrees);
        Mark(target, pointer);
        if (step is PlacingStep.Place or PlacingStep.PlaceAndStop)
        {
            var placing = place;
            if (step == PlacingStep.PlaceAndStop)
            {
                Disarm();
            }

            placing(target, gesture.HeadingDegrees);
        }
    }

    // Dalamud hands ImGui the wheel only over a window that takes input, and otherwise it zooms the game's camera. While
    // Ctrl is held a window the size of the screen takes it instead; any other window of ours still lies above it.
    private static (bool OverAnotherWindow, float Wheel) CatchTheWheel(ImGuiIOPtr io)
    {
        ImGui.SetNextWindowPos(Vector2.Zero);
        ImGui.SetNextWindowSize(io.DisplaySize);
        var hovered = false;
        if (ImGui.Begin("##phantasmagoria-placing", WheelCatcher))
        {
            hovered = ImGui.IsWindowHovered();
        }

        ImGui.End();
        return hovered ? (false, io.MouseWheel) : (io.WantCaptureMouse, 0f);
    }

    // Dalamud only passes mouse buttons to ImGui while a plugin window is under the pointer, so world clicks are read from the system.
    private static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & HeldBit) != 0;

    private const int LeftMouseButton = 0x01;
    private const int RightMouseButton = 0x02;
    private const int EscapeKey = 0x1B;
    private const int HeldBit = 0x8000;

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);

    private void Mark(Vector3 target, Vector2 pointer)
    {
        var canvas = ImGui.GetBackgroundDrawList();
        if (gameGui.WorldToScreen(target, out var onScreen))
        {
            canvas.AddCircle(onScreen, MarkerRadius, MarkerColour, 24, 2f);
            var radians = gesture.HeadingDegrees / DegreesPerRadian;
            var ahead = target + new Vector3(MathF.Sin(radians), 0f, MathF.Cos(radians)) * HeadingLength;
            if (gameGui.WorldToScreen(ahead, out var aheadOnScreen))
            {
                canvas.AddLine(onScreen, aheadOnScreen, MarkerColour, 2f);
            }
        }

        var turned = gesture.HeadingDegrees == 0f ? string.Empty : $"  ·  turned {gesture.HeadingDegrees:0}°";
        canvas.AddText(pointer + new Vector2(MarkerRadius + 6f, MarkerRadius), MarkerColour, $"Click to place {Label}{turned}");
    }
}
