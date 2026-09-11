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
    private static readonly double[] ShotIntervals = [0.25, 0.5, 1, 2, 4];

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
                "A cue is a timed change that plays for everyone here at once. Make one with the plus button above, then add tracks for the lights, furnishings and sky it should change.");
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
        var whyNotAdd = deck.WhyNotEdit ?? (deck.Cues.Count >= CueLimits.Cues ? $"A scene holds at most {CueLimits.Cues} cues." : null);
        if (Kit.IconButton(FontAwesomeIcon.Plus, "Add an empty cue", whyNotAdd) && deck.Add(deck.Cues.FreshLabel()) is { } added)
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

        Kit.Tip(deck.WhyNotEdit ?? "Shown on its pad.");
        Kit.NextInRow(Kit.Scaled(86f));
        ImGui.SetNextItemWidth(Kit.Scaled(86f));
        ImGui.InputFloat("##length", ref durationDraft, 0f, 0f, "%.2f s");
        durationIsBeingTyped = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit() && float.IsFinite(durationDraft))
        {
            deck.SetDuration(cue.Id, (int)Math.Clamp(MathF.Round(durationDraft * 1000f), 0f, CueLimits.LongestMs));
        }

        Kit.Tip(deck.WhyNotEdit ?? "Length. The cue then holds its last values.");
    }

    private void DrawTransport(Cue cue)
    {
        Kit.NextInRow(Kit.IconButtonWidth);
        if (deck.IsRehearsing)
        {
            if (Kit.IconButton(FontAwesomeIcon.EyeSlash, "End preview", lit: true, colour: Palette.Caution))
            {
                deck.EndRehearsal();
            }
        }
        else if (Kit.IconButton(FontAwesomeIcon.Play, "Preview from the start, only for you", deck.WhyNotEdit))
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
        if (Kit.IconButton(FontAwesomeIcon.Stop, "Stop: the scene snaps back", deck.WhyNotFire ?? (isPerformed ? null : "Not playing.")))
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
        var whyNoBeat = club.Tempo is null ? "No tempo. Set one in the Beat panel." : null;
        if (Kit.IconButton(
                FontAwesomeIcon.Music,
                onTheBeat ? "Ruler in beats. Click for seconds." : "Ruler in seconds. Click for beats.",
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
        var what = deck.Rehearsing is { } rehearsed ? $"Previewing {rehearsed.Label}: only you see this." : "Previewing: only you see this.";
        ImGui.TextColored(Palette.Caution, what);
        ImGui.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0f, ImGui.GetContentRegionAvail().X - Kit.ButtonWidth("End preview")));
        if (ImGui.Button("End preview"))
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

        Kit.Tip(whyNot ?? "One thing the cue changes.");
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

    private void DrawRuler(Cue cue, TimeGrid grid, bool inBeats, TimeGrid? snapTo, int playhead)
    {
        var size = new Vector2(laneWidth, Kit.Scaled(RulerHeight));
        var corner = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("ruler", size);
        if (ImGui.IsItemActive() && deck.CanEdit)
        {
            MovePlayhead(cue, LandingOf(cue, ImGui.GetIO().MousePos.X - corner.X, snapTo), scrubbing: true);
        }
        else if (ImGui.IsItemHovered())
        {
            Kit.Tip(deck.WhyNotEdit ?? "Drag to preview. Only you see it.");
        }

        var canvas = ImGui.GetWindowDrawList();
        var far = corner + size;
        canvas.AddRectFilled(corner, far, Palette.Packed(Palette.Raised), Kit.Scaled(3f));
        canvas.PushClipRect(corner, far, true);

        var (from, to) = (scale.MsAt(0f), Math.Min(scale.MsAt(size.X), cue.DurationMs));
        var (firstMark, lastMark) = grid.LinesBetween(from, to);
        var markColour = Palette.Packed(Palette.Faded(inBeats ? Palette.Accent : Palette.Muted, 0.55f));
        for (var line = firstMark; line <= lastMark; line++)
        {
            var x = MathF.Round(corner.X + scale.XOf(grid.At(line)));
            canvas.AddLine(new Vector2(x, far.Y - size.Y * (grid.IsStrong(line) ? 0.45f : 0.2f)), new Vector2(x, far.Y), markColour);
        }

        var seconds = TimeGrid.InSeconds(scale.PixelsPerSecond, Kit.Scaled(64f));
        var (firstLabel, lastLabel) = seconds.LinesBetween(from, scale.MsAt(size.X));
        for (var line = firstLabel; line <= lastLabel; line++)
        {
            var x = MathF.Round(corner.X + scale.XOf(seconds.At(line)));
            canvas.AddText(new Vector2(x + Kit.Scaled(3f), corner.Y + Kit.Scaled(2f)), Palette.Packed(Palette.Muted), RulerLabel(seconds.At(line), seconds.StepMs));
        }

        var end = corner.X + scale.XOf(cue.DurationMs);
        if (end < far.X)
        {
            canvas.AddRectFilled(new Vector2(MathF.Max(end, corner.X), corner.Y), far, Palette.Packed(Palette.Faded(Palette.Base, 0.7f)));
        }

        canvas.AddLine(new Vector2(end, corner.Y), new Vector2(end, far.Y), Palette.Packed(Palette.Muted));

        var at = corner.X + scale.XOf(playhead);
        var grip = Kit.Scaled(6f);
        canvas.AddTriangleFilled(new Vector2(at - grip, corner.Y), new Vector2(at + grip, corner.Y), new Vector2(at, corner.Y + grip * 1.6f), PlayheadColour());
        canvas.AddLine(new Vector2(at, corner.Y), new Vector2(at, far.Y), PlayheadColour(), MathF.Max(1.5f, Kit.Scaled(1.5f)));
        canvas.PopClipRect();
    }

    private void DrawLanes(Cue cue, float header, TimeGrid grid, TimeGrid? snapTo, int playhead)
    {
        if (cue.Tracks.Count == 0)
        {
            ImGui.Spacing();
            Kit.MutedWrapped("This cue changes nothing yet. Add a track for each thing it should change: a light's intensity or colour, a furnishing or group to show or hide, the house lights, or a sky or weather setting.");
            return;
        }

        var origin = ImGui.GetCursorPos();
        var rowHeight = Kit.Scaled(RowHeight);
        var pitch = rowHeight + Kit.Scaled(RowGap);
        for (var index = 0; index < cue.Tracks.Count; index++)
        {
            using var id = ImRaii.PushId(index);
            var track = cue.Tracks[index];
            ImGui.SetCursorPos(origin + new Vector2(0f, index * pitch));
            DrawHeader(cue, track, header, rowHeight);
            ImGui.SetCursorPos(origin + new Vector2(header, index * pitch));
            DrawLane(cue, track, index, new Vector2(laneWidth, rowHeight), grid, snapTo);
        }

        ImGui.SetCursorPos(origin + new Vector2(0f, cue.Tracks.Count * pitch));
        ImGui.Dummy(Vector2.Zero);

        var lanesLeft = ImGui.GetWindowPos().X + header;
        var at = lanesLeft + scale.XOf(playhead);
        if (at >= lanesLeft && at <= lanesLeft + laneWidth)
        {
            var top = ImGui.GetWindowPos().Y;
            ImGui.GetWindowDrawList().AddLine(new Vector2(at, top), new Vector2(at, top + ImGui.GetWindowHeight()), PlayheadColour(), MathF.Max(1.5f, Kit.Scaled(1.5f)));
        }
    }

    private void DrawHeader(Cue cue, CueTrack track, float header, float rowHeight)
    {
        var target = track.Target;
        var corner = ImGui.GetCursorScreenPos();
        var nameWidth = MathF.Max(header - Kit.IconButtonWidth * 2f - Kit.Scaled(6f), 1f);
        var name = words.NameOf(target);
        if (ImGui.InvisibleButton("name", new Vector2(nameWidth, rowHeight)))
        {
            SelectOnTheStage(target);
        }

        var hovered = ImGui.IsItemHovered();
        if (hovered)
        {
            Kit.Tip(target.Kind is CueTargetKind.Environment or CueTargetKind.HouseLights ? name : $"{name}\nClick to select it.");
        }

        var canvas = ImGui.GetWindowDrawList();
        var isChosen = chosen?.Target == target;
        canvas.AddRectFilled(
            corner,
            corner + new Vector2(header - Kit.Scaled(6f), rowHeight),
            Palette.Packed(isChosen ? Palette.Faded(Palette.Accent, 0.16f) : hovered ? Palette.Lifted : Palette.Raised),
            Kit.Scaled(3f));
        var textTop = corner.Y + (rowHeight - ImGui.GetFontSize()) / 2f;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            canvas.AddText(new Vector2(corner.X + Kit.Scaled(7f), textTop), Palette.Packed(Palette.Accent), CueWords.IconOf(target).ToIconString());
        }

        canvas.PushClipRect(corner, corner + new Vector2(nameWidth, rowHeight), true);
        canvas.AddText(new Vector2(corner.X + Kit.Scaled(28f), textTop), Palette.Packed(Palette.Text), name);
        canvas.PopClipRect();

        ImGui.SameLine(0f, 0f);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (rowHeight - ImGui.GetFrameHeight()) / 2f);
        var whyNotCapture = deck.WhyNotEdit
            ?? (track.Keyframes.Count >= CueLimits.KeyframesInATrack ? $"At most {CueLimits.KeyframesInATrack} keyframes." : null)
            ?? (deck.BaseValueOf(target) is null ? "Nothing in the scene to capture." : null);
        if (Kit.IconButton(FontAwesomeIcon.Camera, "Capture the scene's value at the playhead", whyNotCapture, bare: true))
        {
            Capture(cue, target, playheadMs);
        }

        ImGui.SameLine(0f, 0f);
        if (Kit.IconButton(FontAwesomeIcon.Times, "Remove track", deck.WhyNotEdit, bare: true))
        {
            deck.RemoveTrack(cue.Id, target);
        }
    }

    private void DrawLane(Cue cue, CueTrack track, int index, Vector2 size, TimeGrid grid, TimeGrid? snapTo)
    {
        var target = track.Target;
        var corner = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("lane", size);
        var hovered = ImGui.IsItemHovered();
        var pointer = ImGui.GetIO().MousePos.X - corner.X;
        var times = track.Keyframes.Select(keyframe => keyframe.AtMs).ToArray();
        var hit = hovered ? KeyframeHits.Nearest(times, scale, pointer, LanePainter.KeyframeReach) : -1;

        if (ImGui.IsItemActivated())
        {
            if (hit >= 0)
            {
                Choose(target, times[hit]);
                drag = new Drag(target, times[hit], $"move keyframe {++drags}");
            }
            else
            {
                chosen = null;
                MovePlayhead(cue, LandingOf(cue, pointer, snapTo), scrubbing: false);
            }
        }

        if (hovered && hit < 0 && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            AddKeyframe(cue, track, LandingOf(cue, pointer, snapTo));
        }

        if (ImGui.IsItemActive() && drag is { } dragged && dragged.Target == target && deck.CanEdit && ImGui.IsMouseDragging(ImGuiMouseButton.Left, Kit.Scaled(3f)))
        {
            var others = times.Where(at => at != dragged.AtMs).ToArray();
            if (KeyframeHits.Landing(scale.MsAt(pointer), cue.DurationMs, snapTo, others) is { } to
                && to != dragged.AtMs
                && deck.MoveKeyframe(cue.Id, target, dragged.AtMs, to, dragged.Gesture))
            {
                dragged = dragged with { AtMs = to };
                drag = dragged;
                chosen = new Chosen(target, to);
            }

            using var tooltip = ImRaii.Tooltip();
            ImGui.TextUnformatted(CueTargetNames.Clock(dragged.AtMs));
        }
        else if (hit >= 0)
        {
            Kit.Tip($"{CueTargetNames.Clock(times[hit])} · {words.Describe(target, track.Keyframes[hit].Value)}");
        }

        if (ImGui.IsItemDeactivated())
        {
            drag = null;
        }

        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            menuAt = (hit >= 0 ? times[hit] : null, LandingOf(cue, pointer, snapTo));
            if (hit >= 0)
            {
                Choose(target, times[hit]);
            }

            ImGui.OpenPopup(LaneMenu);
        }

        if (ImGui.IsItemVisible())
        {
            var canvas = ImGui.GetWindowDrawList();
            canvas.PushClipRect(corner, corner + size, true);
            LanePainter.Background(canvas, corner, size, index % 2 == 1, scale, grid, cue.DurationMs);
            if (CurveOf(cue, track) is { } curve)
            {
                LanePainter.Curve(canvas, corner, size, scale, track, curve, cue.DurationMs, value => words.Describe(target, value));
            }
            else
            {
                LanePainter.Missing(canvas, corner, size);
            }

            LanePainter.Keyframes(canvas, corner, size, scale, track, chosen is { } picked && picked.Target == target ? picked.AtMs : null, hit);
            canvas.PopClipRect();
        }

        DrawLaneMenu(cue, track);
    }

    private void DrawLaneMenu(Cue cue, CueTrack track)
    {
        using var roomy = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(Kit.Scaled(8f), Kit.Scaled(6f)));
        using var menu = ImRaii.Popup(LaneMenu);
        if (!menu)
        {
            return;
        }

        var target = track.Target;
        var hasRoom = track.Keyframes.Count < CueLimits.KeyframesInATrack;
        if (menuAt.KeyframeAtMs is { } at && track.Keyframes.FindIndex(keyframe => keyframe.AtMs == at) is >= 0 and var index)
        {
            Kit.Muted($"Keyframe at {CueTargetNames.Clock(at)}");
            if (!target.Switches)
            {
                using var easing = ImRaii.Menu("Easing", deck.CanEdit);
                if (easing)
                {
                    foreach (var candidate in Enum.GetValues<Easing>())
                    {
                        if (ImGui.MenuItem(CueTargetNames.Of(candidate), string.Empty, candidate == track.Keyframes[index].Easing))
                        {
                            deck.PutKeyframe(cue.Id, target, track.Keyframes[index] with { Easing = candidate });
                        }
                    }
                }
            }

            if (ImGui.MenuItem("Delete keyframe", "Delete", false, deck.CanEdit))
            {
                deck.RemoveKeyframe(cue.Id, target, at);
            }
        }
        else
        {
            Kit.Muted($"At {CueTargetNames.Clock(menuAt.AtMs)}");
            if (ImGui.MenuItem("Add keyframe here", string.Empty, false, deck.CanEdit && hasRoom))
            {
                AddKeyframe(cue, track, menuAt.AtMs);
            }

            if (ImGui.MenuItem("Capture the scene's value here", string.Empty, false, deck.CanEdit && hasRoom && deck.BaseValueOf(target) is not null))
            {
                Capture(cue, target, menuAt.AtMs);
            }
        }

        if (target.Kind == CueTargetKind.EffectFire)
        {
            DrawShots(cue, target);
        }

        ImGui.Separator();
        if (ImGui.MenuItem("Move playhead here"))
        {
            MovePlayhead(cue, menuAt.AtMs, scrubbing: false);
        }
    }

    // Fills a fire row with evenly spaced shots from the start of the cue, in place of the ones it has.
    private void DrawShots(Cue cue, CueTarget target)
    {
        ImGui.Separator();
        var beatMs = club.Tempo is { } tempo ? tempo.SecondsPerBeat * 1000d : (double?)null;
        if (ImGui.MenuItem("Fire on every beat", string.Empty, false, deck.CanEdit && beatMs is not null) && beatMs is { } every)
        {
            deck.Put(cue.FiringEvery(target, every));
        }

        Kit.Tip(beatMs is null
            ? "No tempo. Set one in the Beat panel."
            : $"Replaces this row's shots, up to {CueLimits.KeyframesInATrack}.");

        using var interval = ImRaii.Menu("Fire at even intervals", deck.CanEdit);
        if (!interval)
        {
            return;
        }

        foreach (var seconds in ShotIntervals)
        {
            if (ImGui.MenuItem($"Every {seconds:0.##} s"))
            {
                deck.Put(cue.FiringEvery(target, seconds * 1000d));
            }
        }
    }

    private void DrawScrollbar(Cue cue, float header)
    {
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + header);
        var size = new Vector2(laneWidth, Kit.Scaled(ScrollbarHeight));
        var corner = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("scroll", size);
        var whole = TimeScale.Fitting(cue.DurationMs, laneWidth).MsAcross(laneWidth);
        var shown = scale.MsAcross(laneWidth);
        if (shown >= whole - 1f)
        {
            return;
        }

        var held = ImGui.IsItemActive();
        if (held)
        {
            scale = scale.ScrolledBy(ImGui.GetIO().MouseDelta.X * whole / shown).Within(cue.DurationMs, laneWidth);
        }

        var canvas = ImGui.GetWindowDrawList();
        var rounding = size.Y / 2f;
        canvas.AddRectFilled(corner, corner + size, Palette.Packed(Palette.Raised), rounding);
        var thumbFrom = corner.X + size.X * scale.StartMs / whole;
        var thumbTo = corner.X + size.X * MathF.Min((scale.StartMs + shown) / whole, 1f);
        canvas.AddRectFilled(
            new Vector2(thumbFrom, corner.Y),
            new Vector2(thumbTo, corner.Y + size.Y),
            Palette.Packed(held || ImGui.IsItemHovered() ? Palette.Muted : Palette.Pressed),
            rounding);
    }

    private void ZoomAndScrollWithTheMouse(float lanesLeft)
    {
        if (!ImGui.IsWindowHovered(ImGuiHoveredFlags.ChildWindows | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem))
        {
            return;
        }

        var io = ImGui.GetIO();
        if (io.MouseWheel != 0f && io.KeyCtrl)
        {
            scale = scale.ZoomedAbout(io.MousePos.X - lanesLeft, MathF.Pow(ZoomStep, io.MouseWheel));
        }
        else if (io.MouseWheel != 0f && io.KeyShift)
        {
            scale = scale.ScrolledBy(-io.MouseWheel * Kit.Scaled(WheelScroll));
        }

        if (io.MouseWheelH != 0f)
        {
            scale = scale.ScrolledBy(-io.MouseWheelH * Kit.Scaled(WheelScroll));
        }

        if (ImGui.IsMouseDragging(ImGuiMouseButton.Middle))
        {
            scale = scale.ScrolledBy(-io.MouseDelta.X);
        }
    }

    private void DrawChosen(Cue cue)
    {
        Kit.Heading("Keyframe");
        if (chosen is { } picked
            && cue.TrackFor(picked.Target) is { } track
            && track.Keyframes.FindIndex(keyframe => keyframe.AtMs == picked.AtMs) is >= 0 and var index)
        {
            chosen = editor.Draw(cue, track, track.Keyframes[index], choosings) is { } at ? picked with { AtMs = at } : null;
            return;
        }

        Kit.MutedWrapped("Double-click a row to add a keyframe. Drag to move it (Alt: no snap). Right-click for more.");
        Kit.MutedWrapped("Drag the ruler to preview. Ctrl+wheel zooms. Shift+wheel or middle-drag scrolls.");
    }

    // Where the cue is, when it is being rehearsed or is running for everyone. Otherwise where the playhead was last put.
    private int PlayheadOf(Cue cue)
    {
        if (deck.Rehearsing is { } rehearsed && rehearsed.CueId == cue.Id)
        {
            return playheadMs = (int)rehearsed.ElapsedMs;
        }

        foreach (var playing in deck.Playing)
        {
            if (playing.CueId == cue.Id && playing.State == PlayState.Running)
            {
                return (int)playing.ElapsedMs;
            }
        }

        return playheadMs = Math.Clamp(playheadMs, 0, cue.DurationMs);
    }

    private uint PlayheadColour() => Palette.Packed(deck.IsRehearsing ? Palette.Caution : Palette.Text);

    private void MovePlayhead(Cue cue, int ms, bool scrubbing)
    {
        playheadMs = ms;
        if (scrubbing || deck.IsRehearsing)
        {
            deck.Scrub(cue.Id, ms);
        }
    }

    private int LandingOf(Cue cue, float pointer, TimeGrid? snapTo) => KeyframeHits.Landing(scale.MsAt(pointer), cue.DurationMs, snapTo, []) ?? 0;

    private void Choose(CueTarget target, int atMs)
    {
        if (chosen != new Chosen(target, atMs))
        {
            chosen = new Chosen(target, atMs);
            choosings++;
        }
    }

    // A new keyframe takes the value the lane already has there, so adding one changes nothing until it is edited.
    // On a visibility lane it takes the other, and on a furnishing's the next state, since a keyframe that repeats the one before it would never do anything.
    // On a fire lane every keyframe is a shot.
    private void AddKeyframe(Cue cue, CueTrack track, int atMs)
    {
        if (!deck.CanEdit || track.Keyframes.Count >= CueLimits.KeyframesInATrack)
        {
            return;
        }

        var target = track.Target;
        var standing = TrackPreview.Of(bench.Scene, track, Real)?.At(atMs) ?? deck.BaseValueOf(target);
        var value = target.ValueKind switch
        {
            _ when target.Kind == CueTargetKind.EffectFire => CueValue.Shown(true),
            CueValueKind.Shown => CueValue.Shown(!(standing?.IsShown ?? true)),
            CueValueKind.State => CueValue.InState(words.StatesOf(target.Item).After(standing?.AsState)),
            CueValueKind.Colour => standing ?? CueValue.Colour(Vector3.One),
            _ => standing ?? default,
        };
        if (deck.PutKeyframe(cue.Id, target, new Keyframe(atMs, value)))
        {
            Choose(target, atMs);
        }
    }

    private void Capture(Cue cue, CueTarget target, int atMs)
    {
        var easing = cue.TrackFor(target)?.Keyframes.Find(keyframe => keyframe.AtMs == atMs).Easing ?? Easing.Linear;
        if (deck.BaseValueOf(target) is { } value && deck.PutKeyframe(cue.Id, target, new Keyframe(atMs, value, easing)))
        {
            Choose(target, atMs);
        }
    }

    private void DeleteChosen()
    {
        if (chosen is { } picked && focus.Cue is { } cue)
        {
            deck.RemoveKeyframe(cue, picked.Target, picked.AtMs);
            chosen = null;
        }
    }

    private void ForgetAKeyframeThatIsGone(Cue cue)
    {
        if (chosen is { } picked && drag is null && cue.TrackFor(picked.Target)?.Keyframes.Exists(keyframe => keyframe.AtMs == picked.AtMs) != true)
        {
            chosen = null;
        }
    }

    private void SelectOnTheStage(CueTarget target)
    {
        if (target.Group is { } group)
        {
            bench.Selection.Select(bench.Scene.MembersOf(group));
        }
        else if (target.Item != Guid.Empty && bench.Scene.Contains(target.Item))
        {
            bench.Selection.Selected = target.Item;
        }
    }

    // Sampled again only when the track, the value it starts from, or the stretch in view has changed.
    private LaneCurve? CurveOf(Cue cue, CueTrack track)
    {
        var samples = LaneCurve.SamplesFor(laneWidth);
        var from = (int)MathF.Max(scale.MsAt(0f), 0f);
        var to = Math.Max((int)MathF.Min(scale.MsAt(laneWidth), cue.DurationMs), from + 1);
        var standing = deck.BaseValueOf(track.Target);
        if (curves.TryGetValue(track.Target, out var held)
            && held.Track.Equals(track)
            && held.Base == standing
            && held.FromMs == from
            && held.ToMs == to
            && held.Samples == samples)
        {
            return held.Curve;
        }

        var curve = LaneCurve.Of(bench.Scene, track, from, to, samples, Real);
        curves[track.Target] = new Sampled(track, standing, from, to, samples, curve);
        return curve;
    }

    private static string RulerLabel(double ms, double stepMs)
    {
        if (ms >= 60_000d)
        {
            return $"{(int)(ms / 60_000d)}:{ms % 60_000d / 1000d:00}";
        }

        return stepMs >= 1000d ? $"{ms / 1000d:0}s" : $"{ms / 1000d:0.##}s";
    }
}
