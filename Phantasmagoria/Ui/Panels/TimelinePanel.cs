using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Cues;
using Phantasmagoria.Core.Environment;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Panels.Timeline;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// One cue laid out in time: a lane for each track, its keyframes to drag, and a playhead to scrub in rehearsal.
internal sealed class TimelinePanel(
    Workbench bench,
    CueDeck deck,
    ClubKit club,
    CueFocus focus,
    CueWords words,
    KeyframeEditor editor,
    TrackMenu trackMenu,
    EnvironmentDirector director) : IStudioPanel
{
    private const float RulerHeight = 28f;
    private const float RowHeight = 30f;
    private const float RowGap = 2f;
    private const float WidestHeader = 230f;
    private const float EditorWidth = 260f;
    private const float EditorHeightWhenNarrow = 150f;
    private const float ScrollbarHeight = 10f;
    private const float ZoomStep = 1.25f;
    private const float WheelScroll = 80f;
    private const float ClosestGridLines = 14f;
    private const int LabelBytes = CueLimits.LongestLabel * 4;
    private const string LaneMenu = "lane-menu";

    private sealed record Sampled(CueTrack Track, CueValue? Base, int FromMs, int ToMs, int Samples, LaneCurve? Curve);

    private readonly record struct Chosen(CueTarget Target, int AtMs);

    private readonly record struct Drag(CueTarget Target, int AtMs, string Gesture);

    private readonly Dictionary<CueTarget, Sampled> curves = [];
    private TimeScale scale;
    private Guid? shownCue;
    private float laneWidth = 1f;
    private bool snaps = true;
    private bool onTheBeat = true;
    private int playheadMs;
    private Chosen? chosen;
    private int choosings;
    private Drag? drag;
    private int drags;
    private (int? KeyframeAtMs, int AtMs) menuAt;
    private string labelDraft = string.Empty;
    private bool labelIsBeingTyped;
    private float durationDraft;
    private bool durationIsBeingTyped;

    public string Title => "Timeline";

    public FontAwesomeIcon Icon => FontAwesomeIcon.Film;

    public PanelHome Home => PanelHome.Below;

    private RealEnvironment Real => new(director.LastReal, director.LastRealDayTimeSeconds);
}
