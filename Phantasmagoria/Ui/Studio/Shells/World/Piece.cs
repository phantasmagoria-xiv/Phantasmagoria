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
    private const ImGuiWindowFlags Chrome = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings
        | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoDocking;

    private const int Colours = 2;
    private const int Measures = 3;

    private readonly string name = $"##phantasmagoria-{id}";
    private readonly StudioTheme theme = new();
    private int drawnInFrame = -1;

    // Where it was last drawn, for whoever must keep clear of it.
    public (Vector2 Min, Vector2 Max) Rect { get; private set; }

    public Vector2 Size => Rect.Max - Rect.Min;

    public bool HasFocus { get; private set; }

    public bool WasDrawnThisFrame => drawnInFrame == ImGui.GetFrameCount();

    // The pivot says which point of the piece is put at the place: (0.5, 0) hangs it from the middle of its top edge.
    public Scope Begin(Vector2 at, Vector2 pivot)
    {
        theme.PutOn();
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Palette.Faded(Palette.Base, 0.9f));
        ImGui.PushStyleColor(ImGuiCol.Border, Palette.Border);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, Kit.Scaled(10f));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(Kit.Scaled(7f), Kit.Scaled(5f)));
        ImGuiHelpers.ForceNextWindowMainViewport();
        ImGui.SetNextWindowPos(at, ImGuiCond.Always, pivot);
        var shown = ImGui.Begin(name, Chrome);
        if (shown)
        {
            drawnInFrame = ImGui.GetFrameCount();
        }

        return new Scope(this, shown);
    }

    private void End()
    {
        Rect = (ImGui.GetWindowPos(), ImGui.GetWindowPos() + ImGui.GetWindowSize());
        HasFocus = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows);
        ImGui.End();
        ImGui.PopStyleVar(Measures);
        ImGui.PopStyleColor(Colours);
        theme.TakeOff();
    }

    public readonly ref struct Scope(Piece piece, bool shown)
    {
        public static implicit operator bool(Scope scope) => scope.Shown;

        private bool Shown { get; } = shown;

        public void Dispose() => piece.End();
    }
}
