using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// One small window of World-first: put at a point of the game's view each frame and only as large as what it holds,
// so that everywhere it is not, the click reaches the game. A piece given its slots can be dragged by its edge, or by
// any part of it that is not a control. Its edge says which way it steps to keep clear of the game's HUD until a host
// has dragged it. One that does not step aside is placed by its owner and moves only in the host's hand. One that comes
// and goes over the others (a drawer, a message) is not in their way: they don't step aside from it. While the camera
// turns it fades with the rest, unless it is one that must be read.
internal sealed class Piece(string id, Slots? slots = null, EdgeSlot edge = default, bool stepsAside = true, bool inTheWay = true, FadeKind fade = FadeKind.Shell)
{
    private const ImGuiWindowFlags Chrome = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking;

    private readonly string name = $"##phantasmagoria-{id}";
    private readonly StudioTheme theme = new();
    private int drawnInFrame = -1;
    private Vector2 aside;
    private Vector2 asideWhenGrabbed;
    private bool grabbed;
    private bool dragged;

    public string Id => id;

    // Where it was last drawn, for whoever must keep clear of it.
    public (Vector2 Min, Vector2 Max) Rect { get; private set; }

    public Vector2 Size => Rect.Max - Rect.Min;

    public bool HasFocus { get; private set; }

    public bool WasDrawnThisFrame => drawnInFrame == ImGui.GetFrameCount();

    // Asked before this frame's drawing as well as after it.
    public bool WasDrawnLately => ImGui.GetFrameCount() - drawnInFrame <= 1;

    // Whether it stands where it was asked to, neither dragged elsewhere nor stepped aside.
    public bool IsAtHome => aside == Vector2.Zero;

    public bool IsInTheHand => grabbed;

    // The pivot says which point of the piece is put at the place: (0.5, 0) hangs it from the middle of its top edge.
    // A piece given a width keeps it and grows downward only, for words that must wrap. Given a height too, it keeps both.
    public Scope Begin(Vector2 at, Vector2 pivot, float width = 0f, float height = 0f)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * (slots?.StrengthOf(fade) ?? 1f));
        theme.PutOn();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Palette.Faded(Palette.Base, slots is { Solid: true } ? 1f : 0.9f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, Kit.Scaled(10f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(Kit.Scaled(7f), Kit.Scaled(5f)));
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at + AsideFrom(at - pivot * Size), ImGuiCond.Always, pivot);
        if (width > 0f)
        {
            ImGui.SetNextWindowSize(new Vector2(width, height));
        }

        var shown = ImGui.Begin(name, width > 0f ? Chrome : Chrome | ImGuiWindowFlags.AlwaysAutoResize);

        // The piece's own shape is settled once it has begun. What it holds, and any menu it opens, wears the plain theme.
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor();
        drawnInFrame = ImGui.GetFrameCount();
        return new Scope(this, shown);
    }

    // In the hand it follows the pointer. Left where a host put it, it is there at once. Stepping aside, it slides.
    private Vector2 AsideFrom(Vector2 home)
    {
        if (slots is null || dragged)
        {
            return aside;
        }

        var wanted = slots.AsideOf(id, edge, ScreenBox.At(home, Size), stepsAside);
        return aside = slots.WasDragged(id) || !WasDrawnLately ? wanted : slots.Slid(aside, wanted);
    }

    private void End()
    {
        Rect = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        HasFocus = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        if (slots is not null)
        {
            FollowTheHand(slots);
        }

        ImGui.End();
        theme.TakeOff();
        ImGui.PopStyleVar();
    }

    // A press on the piece that no control took picks it up. It moves once the pointer has, and is kept where it is let go.
    private void FollowTheHand(Slots keeper)
    {
        var box = new ScreenBox(Rect.Min, Rect.Max);
        if (inTheWay)
        {
            keeper.Stands(id, box);
        }

        if (!grabbed)
        {
            grabbed = ImGui.IsMouseClicked(ImGuiMouseButton.Left) && ImGui.IsWindowHovered() && !ImGui.IsAnyItemHovered() && !ImGui.IsAnyItemActive();
            asideWhenGrabbed = aside;
            return;
        }

        if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            if (ImGui.IsMouseDragging(ImGuiMouseButton.Left))
            {
                (dragged, aside) = (true, asideWhenGrabbed + ImGui.GetMouseDragDelta(ImGuiMouseButton.Left));
            }

            return;
        }

        if (dragged)
        {
            keeper.Drop(id, box);
        }

        (grabbed, dragged) = (false, false);
    }

    public readonly ref struct Scope(Piece piece, bool shown)
    {
        public static implicit operator bool(Scope scope) => scope.Shown;

        private bool Shown { get; } = shown;

        public void Dispose() => piece.End();
    }
}
