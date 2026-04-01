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

    public void Draw()
    {
        var cue = FocusedCue();
        DrawToolbar(cue);
        if (cue is null)
        {
            Kit.EmptyState(
                FontAwesomeIcon.Film,
                "No cue to show",
                "A cue is a timed change fired for everyone here at once. Make one with the plus above, then add tracks for the lights, furnishings and sky it should change.");
            return;
        }

        DrawRehearsalBanner();
        ForgetAKeyframeThatIsGone(cue);
        if (chosen is not null && deck.CanEdit && ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows))
        {
            bench.DeleteInstead = DeleteChosen;
        }

        var available = ImGui.GetContentRegionAvail();
        var wide = available.X >= Kit.Scaled(700f);
        var tracksSize = wide
            ? new Vector2(available.X - Kit.Scaled(EditorWidth) - ImGui.GetStyle().ItemSpacing.X, available.Y)
            : new Vector2(available.X, MathF.Max(available.Y - Kit.Scaled(EditorHeightWhenNarrow) - ImGui.GetStyle().ItemSpacing.Y, Kit.Scaled(110f)));
        using (var tracks = ImRaii.Child("tracks", Vector2.Max(tracksSize, Vector2.One), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
        {
            if (tracks)
            {
                DrawTracks(cue);
            }
        }

        if (wide)
        {
            ImGui.SameLine();
        }

        using var side = ImRaii.Child("keyframe", Vector2.Zero, true);
        if (side)
        {
            DrawChosen(cue);
        }
    }

    private Cue? FocusedCue()
    {
        if (focus.Cue is not { } id || deck.Find(id) is not { } cue)
        {
            cue = deck.Cues.Count > 0 ? deck.Cues[0] : null;
            focus.Cue = cue?.Id;
        }

        return cue;
    }

    private void DrawToolbar(Cue? cue)
    {
        ImGui.SetNextItemWidth(Kit.Scaled(170f));
        using (var combo = ImRaii.Combo("##cue", cue?.Label ?? "No cue"))
        {
            if (combo)
            {
                foreach (var candidate in deck.Cues)
                {
                    if (ImGui.Selectable($"{candidate.Label}##{candidate.Id}", candidate.Id == cue?.Id))
                    {
                        focus.Cue = candidate.Id;
                    }
                }
            }
        }

        ImGui.SameLine();
        var whyNotAdd = deck.WhyNotEdit ?? (deck.Cues.Count >= CueLimits.Cues ? $"A stage holds at most {CueLimits.Cues} cues." : null);
        if (Kit.IconButton(FontAwesomeIcon.Plus, "Add an empty cue", whyNotAdd) && deck.Add($"Cue {deck.Cues.Count + 1}") is { } added)
        {
            focus.Cue = added;
        }

        if (cue is null)
        {
            return;
        }

        DrawLabelAndLength(cue);
        Kit.RowDivider();
        DrawTransport(cue);
        Kit.RowDivider();
        DrawView(cue);
    }

    private void DrawLabelAndLength(Cue cue)
    {
        if (!labelIsBeingTyped)
        {
            labelDraft = cue.Label;
        }

        if (!durationIsBeingTyped)
        {
            durationDraft = cue.DurationMs / 1000f;
        }

        using var locked = ImRaii.Disabled(!deck.CanEdit);
        Kit.NextInRow(Kit.Scaled(150f));
        ImGui.SetNextItemWidth(Kit.Scaled(150f));
        ImGui.InputTextWithHint("##label", "name", ref labelDraft, LabelBytes);
        labelIsBeingTyped = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit())
        {
            deck.Rename(cue.Id, labelDraft);
        }

        Kit.Tip(deck.WhyNotEdit ?? "The cue's name, as its pad shows it.");
        Kit.NextInRow(Kit.Scaled(86f));
        ImGui.SetNextItemWidth(Kit.Scaled(86f));
        ImGui.InputFloat("##length", ref durationDraft, 0f, 0f, "%.2f s");
        durationIsBeingTyped = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit() && float.IsFinite(durationDraft))
        {
            deck.SetDuration(cue.Id, (int)Math.Clamp(MathF.Round(durationDraft * 1000f), 0f, CueLimits.LongestMs));
        }

        Kit.Tip(deck.WhyNotEdit ?? "How long the cue runs before it holds its last values. Keyframes past a shorter end are brought back to it.");
    }

    private void DrawTransport(Cue cue)
    {
        Kit.NextInRow(Kit.IconButtonWidth);
        if (deck.IsRehearsing)
        {
            if (Kit.IconButton(FontAwesomeIcon.EyeSlash, "End the rehearsal", lit: true, colour: Palette.Caution))
            {
                deck.EndRehearsal();
            }
        }
        else if (Kit.IconButton(FontAwesomeIcon.Play, "Rehearse from the start: the cue plays for you alone, over whatever is being performed", deck.WhyNotEdit))
        {
            deck.Rehearse(cue.Id);
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.Bolt, "Fire for everyone", deck.WhyNotFire, colour: deck.CanFire ? Palette.Good : null))
        {
            deck.Fire(cue.Id);
        }

        ImGui.SameLine();
        var isPerformed = deck.Playing.Any(playing => playing.CueId == cue.Id);
        if (Kit.IconButton(FontAwesomeIcon.Stop, "Stop this cue: the stage cuts back to what lies beneath it", deck.WhyNotFire ?? (isPerformed ? null : "This cue is not being performed.")))
        {
            deck.Stop(cue.Id);
        }
    }

    private void DrawView(Cue cue)
    {
        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.Magnet, snaps ? "Snapping on. Hold Alt to move freely." : "Snapping off", lit: snaps))
        {
            snaps = !snaps;
        }

        ImGui.SameLine();
        var whyNoBeat = club.Tempo is null ? "The stage keeps no beat. Set one in the Beat panel." : null;
        if (Kit.IconButton(
                FontAwesomeIcon.Music,
                onTheBeat ? "Ruled in beats, counted from the start of the cue, with bars drawn stronger. Click to rule in seconds." : "Ruled in seconds. Click to rule in beats.",
                whyNoBeat,
                lit: onTheBeat && whyNoBeat is null))
        {
            onTheBeat = !onTheBeat;
        }

        Kit.NextInRow(Kit.IconButtonWidth);
        if (Kit.IconButton(FontAwesomeIcon.SearchMinus, "Zoom out (Ctrl+wheel)"))
        {
            scale = scale.ZoomedAbout(laneWidth / 2f, 1f / ZoomStep);
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.SearchPlus, "Zoom in (Ctrl+wheel)"))
        {
            scale = scale.ZoomedAbout(laneWidth / 2f, ZoomStep);
        }

        ImGui.SameLine();
        if (Kit.IconButton(FontAwesomeIcon.ArrowsAltH, "Show the whole cue"))
        {
            scale = TimeScale.Fitting(cue.DurationMs, laneWidth);
        }
    }

    private void DrawRehearsalBanner()
    {
        if (!deck.IsRehearsing)
        {
            return;
        }

        using var fill = ImRaii.PushColor(ImGuiCol.ChildBg, Palette.Faded(Palette.Caution, 0.14f));
        using var edge = ImRaii.PushColor(ImGuiCol.Border, Palette.Faded(Palette.Caution, 0.7f));
        var height = ImGui.GetFrameHeight() + ImGui.GetStyle().WindowPadding.Y * 2f;
        using var banner = ImRaii.Child("rehearsal", new Vector2(0f, height), true, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        if (!banner)
        {
            return;
        }

        ImGui.AlignTextToFramePadding();
        Kit.Icon(FontAwesomeIcon.Eye, Palette.Caution);
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        var what = deck.Rehearsing is { } rehearsed ? $"Rehearsing {rehearsed.Label}: only you see this." : "Rehearsing: only you see this.";
        ImGui.TextColored(Palette.Caution, $"{what} Your guests still see the stage as it is performed.");
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - Kit.ButtonWidth("End rehearsal")));
        if (ImGui.Button("End rehearsal"))
        {
            deck.EndRehearsal();
        }
    }

    private void DrawTracks(Cue cue)
    {
        var area = ImGui.GetContentRegionAvail();
        var header = MathF.Min(Kit.Scaled(WidestHeader), area.X * 0.4f);
        laneWidth = MathF.Max(area.X - header - ImGui.GetStyle().ScrollbarSize, 1f);
        if (shownCue != cue.Id)
        {
            (shownCue, scale, chosen, drag, playheadMs) = (cue.Id, TimeScale.Fitting(cue.DurationMs, laneWidth), null, null, 0);
            curves.Clear();
        }

        scale = scale.Within(cue.DurationMs, laneWidth);
        var tempo = onTheBeat ? club.Tempo : null;
        var closest = Kit.Scaled(ClosestGridLines);
        var grid = tempo is not null ? TimeGrid.OnTheBeat(tempo, scale.PixelsPerSecond, closest) : TimeGrid.InSeconds(scale.PixelsPerSecond, closest);
        TimeGrid? snapTo = snaps && !ImGui.GetIO().KeyAlt ? grid : null;
        var playhead = PlayheadOf(cue);
        var lanesLeft = ImGui.GetCursorScreenPos().X + header;

        using var tight = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(0f, Kit.Scaled(RowGap)));
        DrawAddTrack(cue, header);
        ImGui.SameLine(header, 0f);
        DrawRuler(cue, grid, tempo is not null, snapTo, playhead);

        var lanesHeight = ImGui.GetContentRegionAvail().Y - Kit.Scaled(ScrollbarHeight) - Kit.Scaled(RowGap);
        using (var lanes = ImRaii.Child("lanes", new Vector2(0f, MathF.Max(lanesHeight, 1f)), false))
        {
            if (lanes)
            {
                DrawLanes(cue, header, grid, snapTo, playhead);
            }
        }

        DrawScrollbar(cue, header);
        ZoomAndScrollWithTheMouse(lanesLeft);
    }

    private void DrawAddTrack(Cue cue, float header)
    {
        var corner = ImGui.GetCursorScreenPos();
        var size = new Vector2(header - Kit.Scaled(6f), Kit.Scaled(RulerHeight));
        var whyNot = deck.WhyNotEdit;
        bool pressed;
        using (ImRaii.Disabled(whyNot is not null))
        {
            pressed = ImGui.Button("##add-track", size);
        }

        Kit.Tip(whyNot ?? "Give this cue a track: something it changes over its run.");
        var canvas = ImGui.GetWindowDrawList();
        var ink = Palette.Packed(whyNot is null ? Palette.Text : Palette.Muted);
        var textTop = corner.Y + (size.Y - ImGui.GetFontSize()) / 2f;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            canvas.AddText(new Vector2(corner.X + Kit.Scaled(8f), textTop), ink, FontAwesomeIcon.Plus.ToIconString());
        }

        canvas.AddText(new Vector2(corner.X + Kit.Scaled(28f), textTop), ink, cue.Tracks.Count == 0 ? "Add track" : $"Add track ({cue.Tracks.Count}/{CueLimits.TracksInACue})");
        if (pressed)
        {
            ImGui.OpenPopup(TrackMenu.Id);
        }

        using var roomy = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(Kit.Scaled(8f), Kit.Scaled(6f)));
        trackMenu.Draw(cue, playheadMs);
    }
}
