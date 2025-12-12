using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Ui;

internal sealed class PlacementTool(IGameGui gameGui)
{
    private const float MarkerRadius = 12f;
    private const float FurthestDragThatIsStillAClick = 6f;
    private static readonly uint MarkerColour = ImGui.GetColorU32(new Vector4(0.4f, 1f, 0.6f, 1f));

    private object? owner;
    private string label = string.Empty;
    private Action<Vector3>? place;
    private Vector2? pressedAt;

    public bool IsArmedBy(object candidate) => ReferenceEquals(owner, candidate);

    public void Arm(object newOwner, string what, Action<Vector3> placeAt) =>
        (owner, label, place, pressedAt) = (newOwner, what, placeAt, null);

    public void Disarm() => (owner, place, pressedAt) = (null, null, null);

    public Vector3? WorldUnder(Vector2 screenPoint) =>
        gameGui.ScreenToWorld(screenPoint, out var world) ? world : null;

    public void Draw()
    {
        if (place is null)
        {
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            Disarm();
            return;
        }

        var pointer = ImGui.GetMousePos();
        if (ImGui.GetIO().WantCaptureMouse)
        {
            pressedAt = null;
            return;
        }

        if (WorldUnder(pointer) is not { } target)
        {
            return;
        }

        Mark(target, pointer);
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            pressedAt = pointer;
        }

        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left) && pressedAt is { } pressed)
        {
            pressedAt = null;
            if (Vector2.Distance(pressed, pointer) <= FurthestDragThatIsStillAClick)
            {
                place(target);
            }
        }
    }

    private void Mark(Vector3 target, Vector2 pointer)
    {
        var canvas = ImGui.GetBackgroundDrawList();
        if (gameGui.WorldToScreen(target, out var onScreen))
        {
            canvas.AddCircle(onScreen, MarkerRadius, MarkerColour, 24, 2f);
        }

        canvas.AddText(pointer + new Vector2(MarkerRadius + 6f, MarkerRadius), MarkerColour, $"Click to place {label}  (Esc to stop)");
    }
}
