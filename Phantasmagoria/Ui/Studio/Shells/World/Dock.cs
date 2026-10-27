using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Ui.Studio.Chrome;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// The tool row as one capsule at the bottom of the game's view. It holds what the workspace needs every minute. Lining
// things up shows while something is selected. With no stage to work on, a notice stands in its place. Perform has no
// dock: its console holds what a show needs. In Light the dock's Cues button raises that console.
internal sealed class Dock(
    Workbench bench,
    HistoryTools history,
    HandleTools handles,
    PlaceTools place,
    ArrangeTools arrange,
    SceneMenu scene,
    StageNotices notices,
    ShowConsole console,
    Slots slots)
{
    private const string Cues = "Cues";

    private const float MostOfTheScreen = 0.6f;
    private const float NoticeWidth = 420f;

    private readonly Piece tools = new("dock", slots, EdgeSlot.Bottom);
    private readonly Piece notice = new("stage-notice", slots, EdgeSlot.Bottom, stepsAside: false, inTheWay: false, fade: FadeKind.Never);
    private float widthWithWords;

    public IReadOnlyList<Piece> Pieces => [tools, notice];

    public bool IsShown => tools.WasDrawnThisFrame || notice.WasDrawnThisFrame;

    public bool IsAtHome => !tools.WasDrawnThisFrame || tools.IsAtHome;

    public (Vector2 Min, Vector2 Max) Rect => (tools.WasDrawnThisFrame ? tools : notice).Rect;

    // Wider than most of the screen, the dock drops its words and keeps its icons.
    public void Draw(Vector2 bottomMiddle, float screenWidth)
    {
        var pivot = new Vector2(0.5f, 1f);
        if (bench.Stage is null || bench.IsClosed)
        {
            using var standsIn = notice.Begin(bottomMiddle, pivot, MathF.Min(Kit.Scaled(NoticeWidth), screenWidth));
            if (standsIn)
            {
                notices.Draw(inAPiece: true);
            }

            return;
        }

        if (bench.Workspace == Workspace.Perform)
        {
            return;
        }

        var inLight = bench.Workspace == Workspace.Light;
        var roomy = widthWithWords <= screenWidth * MostOfTheScreen;
        using var shown = tools.Begin(bottomMiddle, pivot);
        if (!shown)
        {
            return;
        }

        var room = new ChromeRoom(roomy, InAPiece: true);
        var whyNot = bench.WhyNoEditing();
        history.Draw(whyNot);
        room.Divider();
        handles.Draw(room);
        handles.DrawSnapping(room);
        room.Divider();
        place.Draw(room, whyNot);
        room.Next(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.Compress, Shortcuts.WithShortcut("Focus: hide the controls", StudioCommand.Focus)))
        {
            bench.FocusOrNot();
        }

        if (bench.Selection.All.Count > 0)
        {
            room.Divider();
            arrange.Draw(room, whyNot);
        }

        if (inLight)
        {
            room.Divider();
            ImGui.SameLine();
            scene.DrawLook(roomy: false);
            ImGui.SameLine();
            DrawCues(roomy);
        }

        var wordsOfCues = inLight ? Kit.IconTextButtonWidth(FontAwesomeIcon.Th, Cues) - Kit.IconButtonWidth : 0f;
        widthWithWords = ImGui.GetWindowSize().X + (roomy ? 0f : PlaceTools.WidthOfItsWords + wordsOfCues);
    }

    private void DrawCues(bool roomy)
    {
        var raised = console.IsRaised;
        var tip = raised
            ? "Lower the cue console."
            : "Raise the cue console.";
        if (Kit.IconTextOrIconButton(roomy, FontAwesomeIcon.Th, Cues, tip, colour: raised ? Palette.Accent : null, fill: raised ? Palette.Faded(Palette.Accent, 0.3f) : null))
        {
            console.Toggle();
        }
    }
}
