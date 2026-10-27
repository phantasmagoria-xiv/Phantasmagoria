using System.Numerics;
using Dalamud.Bindings.ImGui;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Interop.Cameras;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// Where each piece of World-first that can be moved stands this frame: where the host dragged it, which is kept between
// sessions, or else its home, or a step aside from the game's HUD. The host's hand wins: a dragged piece is the survey's
// no longer, until everything is put back. It also carries how the pieces are drawn this frame: how far they are faded
// while the camera turns, whether they are solid, and whether they move at once.
internal sealed class Slots(Workbench bench, HudSurvey hud, Func<bool> lessMotionIsAskedFor)
{
    private const float Gap = 8f;
    private const float SlideRate = 14f;

    private readonly ShellFade fade = new();
    private readonly Dictionary<string, SteppingAside> asides = [];
    private readonly Dictionary<string, (ScreenBox Box, int InFrame)> standing = [];

    public ScreenBox Screen { get; private set; }

    public bool LessMotion { get; private set; }

    public bool Solid => Kept.Solid;

    public float StrengthOf(FadeKind kind) => fade.Of(kind);

    private WorldShellLayout Kept => bench.Layouts.Layout.InTheWorld;

    // Once a frame, before any piece is placed.
    public void Follow(Vector2 corner, Vector2 size)
    {
        Screen = ScreenBox.At(corner, size);
        hud.Follow(keepsClear: !Kept.OverTheHud);
        LessMotion = Kept.LessMotion || lessMotionIsAskedFor();
        fade.Follow(GameCamera.Read()?.View, Environment.TickCount64, ImGui.GetIO().DeltaTime, Kept.Fade, LessMotion);
    }

    public bool WasDragged(string piece) => Kept.SlotOf(piece) is not null;

    // How far from its home a piece stands.
    public Vector2 AsideOf(string piece, EdgeSlot edge, ScreenBox home, bool stepsAside)
    {
        if (Kept.SlotOf(piece) is { } kept)
        {
            return EdgeSlots.Place(kept, home.Size, Screen, Kit.Scale).Min - home.Min;
        }

        if (!stepsAside)
        {
            return Vector2.Zero;
        }

        if (!asides.TryGetValue(piece, out var aside))
        {
            asides[piece] = aside = new SteppingAside();
        }

        return aside.Follow(home, edge, Screen, hud.Settled, OthersThan(piece), Kit.Scaled(Gap));
    }

    // A piece slides to where it is wanted, and is there once it is within half a pixel. With less motion it is there at once.
    public Vector2 Slid(Vector2 shown, Vector2 wanted)
    {
        if (LessMotion)
        {
            return wanted;
        }

        var next = Vector2.Lerp(shown, wanted, 1f - MathF.Exp(-ImGui.GetIO().DeltaTime * SlideRate));
        return Vector2.Distance(next, wanted) < 0.5f ? wanted : next;
    }

    public void Stands(string piece, ScreenBox box) => standing[piece] = (box, ImGui.GetFrameCount());

    // Let go of after a drag: the place is kept by its nearest slot.
    public void Drop(string piece, ScreenBox box) =>
        bench.Layouts.Change(layout => layout.WithWorld(layout.InTheWorld.WithSlot(piece, EdgeSlots.Nearest(box, Screen, Kit.Scale))));

    // A piece let go of by the host stands where its owner puts it again.
    public void PutBack(string piece) => bench.Layouts.Change(layout => layout.WithWorld(layout.InTheWorld.WithoutSlot(piece)));

    // What a drawer must end before: the other pieces, and the game's HUD unless its rail was dragged.
    public IReadOnlyList<ScreenBox> InTheWayOf(string piece, bool withTheHud) =>
        withTheHud ? [.. OthersThan(piece), .. hud.Settled.Boxes] : OthersThan(piece);

    private List<ScreenBox> OthersThan(string piece)
    {
        var frame = ImGui.GetFrameCount();
        List<ScreenBox> others = [];
        foreach (var (other, stood) in standing)
        {
            if (other != piece && frame - stood.InFrame <= 1)
            {
                others.Add(stood.Box);
            }
        }

        return others;
    }
}
