using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// One small window of World-first: put at a point of the game's view each frame and only as large as what it holds,
// so that everywhere it is not, the click reaches the game.
internal sealed class Piece(string id)
{
    private const ImGuiWindowFlags Chrome = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking;

    private readonly string name = $"##phantasmagoria-{id}";
    private readonly StudioTheme theme = new();
    private int drawnInFrame = -1;

    // Where it was last drawn, for whoever must keep clear of it.
    public (Vector2 Min, Vector2 Max) Rect { get; private set; }

    public Vector2 Size => Rect.Max - Rect.Min;

    public bool HasFocus { get; private set; }

    public bool WasDrawnThisFrame => drawnInFrame == ImGui.GetFrameCount();

    // Asked before this frame's drawing as well as after it.
    public bool WasDrawnLately => ImGui.GetFrameCount() - drawnInFrame <= 1;

    // The pivot says which point of the piece is put at the place: (0.5, 0) hangs it from the middle of its top edge.
    // A piece given a width keeps it and grows downward only, for words that must wrap. Given a height too, it keeps both.
    public Scope Begin(Vector2 at, Vector2 pivot, float width = 0f, float height = 0f)
    {
        theme.PutOn();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Palette.Faded(Palette.Base, 0.9f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, Kit.Scaled(10f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(Kit.Scaled(7f), Kit.Scaled(5f)));
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at, ImGuiCond.Always, pivot);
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

    private void End()
    {
        Rect = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        HasFocus = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        ImGui.End();
        theme.TakeOff();
    }

    public readonly ref struct Scope(Piece piece, bool shown)
    {
        public static implicit operator bool(Scope scope) => scope.Shown;

        private bool Shown { get; } = shown;

        public void Dispose() => piece.End();
    }
}
