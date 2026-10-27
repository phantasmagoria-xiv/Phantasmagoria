using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Ui.Studio.Shells.World;

// Where the large parts of the game's own HUD are, read a few times a second so the pieces of World-first can keep
// clear of them. Other plugins' windows cannot be seen from here. A host drags a piece clear of those.
internal sealed class HudSurvey(IGameGui gameGui)
{
    private const long EveryMs = 250;
    private const float MostOfTheScreen = 0.5f;

    // The hotbars and the cross hotbars, the minimap, the chat log, the party and duty lists, the HP and MP bars, the
    // main menu, the experience bar and the server info bar. The target bars are left out: they come and go with every target.
    private static readonly string[] Parts =
    [
        "_ActionBar", "_ActionBar01", "_ActionBar02", "_ActionBar03", "_ActionBar04", "_ActionBar05", "_ActionBar06", "_ActionBar07", "_ActionBar08", "_ActionBar09",
        "_ActionCross", "_ActionDoubleCrossL", "_ActionDoubleCrossR",
        "_NaviMap", "ChatLog", "_PartyList", "_ToDoList", "_ParameterWidget", "_MainCommand", "_Exp", "_DTR",
    ];

    private readonly List<ScreenBox> seen = [];
    private long surveyedAt;
    private int followedInFrame = -2;

    public SettledHud Settled { get; } = new();

    // Once a frame while World-first is drawn. With the HUD hidden, or not to be kept clear of, nothing is in the way.
    public void Follow(bool keepsClear)
    {
        var frame = ImGui.GetFrameCount();
        var resumed = frame - followedInFrame > 1;
        followedInFrame = frame;
        if (!keepsClear || gameGui.GameUiHidden)
        {
            Settled.Clear();
            return;
        }

        var now = Environment.TickCount64;
        if (resumed)
        {
            Settled.Clear();
        }
        else if (now - surveyedAt < EveryMs)
        {
            return;
        }

        surveyedAt = now;
        Look();
        Settled.Follow(seen, now);
    }

    private void Look()
    {
        seen.Clear();
        var screen = ImGuiHelpers.MainViewport;
        foreach (var name in Parts)
        {
            var part = gameGui.GetAddonByName(name);
            if (part.IsNull || !part.IsReady || !part.IsVisible)
            {
                continue;
            }

            var size = part.ScaledSize;
            if (size.X > 1f && size.Y > 1f && size.X * size.Y < screen.Size.X * screen.Size.Y * MostOfTheScreen)
            {
                seen.Add(ScreenBox.At(screen.Pos + part.Position, size));
            }
        }
    }
}
