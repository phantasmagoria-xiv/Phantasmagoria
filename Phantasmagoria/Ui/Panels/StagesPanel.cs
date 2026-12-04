using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Studio;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Studio;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui.Panels;

// Every stage the player can build on or look after, theirs first and then each group's, with the settings of the one
// chosen below the list.
internal sealed class StagesPanel(StagesLink stages, StageSettings settings, StagePlaces places) : IStudioPanel
{
    private Guid? chosen;
    private bool hasChosen;

    public string Title => "Stages";

    public FontAwesomeIcon Icon => FontAwesomeIcon.MapMarkedAlt;

    public PanelHome Home => PanelHome.Left;

    public void Draw()
    {
        stages.Follow();
        if (stages.WhyNot is { } whyNot)
        {
            Kit.EmptyState(FontAwesomeIcon.Link, "Your stages", whyNot);
            return;
        }

        // The stage the Studio is on is chosen to begin with.
        if (!hasChosen && settings.Here is { } here)
        {
            (chosen, hasChosen) = (here, true);
        }
        if (Kit.IconButton(FontAwesomeIcon.SyncAlt, "Refresh", stages.IsLoading ? "Asking Lantern." : null))
        {
            stages.Refresh();
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Kit.Muted(stages.IsLoading ? "Asking Lantern…" : Counted.Of(stages.Sections.Sum(section => section.Stages.Count), "stage"));

        var entry = chosen is { } id ? stages.EntryOf(id) : null;
        var listHeight = entry is null ? 0f : MathF.Max(ImGui.GetFrameHeight() * 4f, ImGui.GetContentRegionAvail().Y * 0.4f);
        using (var list = ImRaii.Child("stages-list", new Vector2(0f, listHeight), true))
        {
            if (list)
            {
                DrawList();
            }
        }

        if (entry is null)
        {
            return;
        }

        using var details = ImRaii.Child("stages-details", Vector2.Zero);
        if (!details)
        {
            return;
        }

        settings.Draw(entry);
    }

    private void DrawList()
    {
        var here = settings.Here;
        foreach (var section in stages.Sections)
        {
            Kit.Heading(section.Title);
            if (stages.Problems.TryGetValue(section.Group.TroupeId, out var problem))
            {
                Kit.Notice(FontAwesomeIcon.ExclamationTriangle, problem, Palette.Caution);
            }
            else if (!section.Asked)
            {
                Kit.Muted("Asking Lantern…");
            }
            else if (section.Stages.Count == 0)
            {
                Kit.Muted(section.Group.MayRegisterVenues ? "None yet. Register a house or set down an anchor." : "None yet.");
            }

            foreach (var entry in section.Stages)
            {
                if (DrawRow(entry, entry.Id == chosen, entry.Id == here))
                {
                    (chosen, hasChosen) = (entry.Id == chosen ? null : entry.Id, true);
                }
            }

            ImGui.Spacing();
        }
    }

    // Two lines: the icon, name and whether the Studio is on it. Then its standing and where it is.
    private bool DrawRow(StageEntry entry, bool isOn, bool isHere)
    {
        using var id = ImRaii.PushId(entry.Id.ToString());
        var line = ImGui.GetTextLineHeightWithSpacing();
        var height = line * 2f + ImGui.GetStyle().FramePadding.Y;
        var width = ImGui.GetContentRegionAvail().X;
        var corner = ImGui.GetCursorScreenPos();
        var clicked = ImGui.Selectable("##row", isOn, ImGuiSelectableFlags.None, new Vector2(0f, height));
        Kit.Tip(isHere ? "The Studio is on it." : null);

        var canvas = ImGui.GetWindowDrawList();
        var padding = Kit.Scaled(4f);
        var icon = entry.IsAnchor ? FontAwesomeIcon.MapMarkerAlt : FontAwesomeIcon.Home;
        var iconColumn = Kit.Scaled(22f);
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            canvas.AddText(corner + new Vector2(padding, padding), Palette.Packed(isOn ? Palette.Accent : Palette.Muted), icon.ToIconString());
        }

        var textLeft = corner.X + iconColumn + padding;
        var room = width - iconColumn - padding * 2f;
        var hereMark = isHere ? "Here" : string.Empty;
        var hereWidth = isHere ? ImGui.CalcTextSize(hereMark).X + padding : 0f;
        canvas.AddText(new Vector2(textLeft, corner.Y + padding), Palette.Packed(Palette.Text), Kit.Fitted(entry.Name, room - hereWidth));
        if (isHere)
        {
            canvas.AddText(new Vector2(corner.X + width - hereWidth, corner.Y + padding), Palette.Packed(Palette.Accent), hereMark);
        }

        var standing = StagePhrases.Standing(entry);
        var ink = StageSettings.InkOf(standing.Tone);
        var pillTop = corner.Y + padding + line;
        var pillWidth = ImGui.CalcTextSize(standing.Text).X + padding * 2f;
        var pillCorner = new Vector2(textLeft, pillTop);
        canvas.AddRectFilled(pillCorner, pillCorner + new Vector2(pillWidth, ImGui.GetTextLineHeight()), Palette.Packed(Palette.Faded(ink, 0.15f)), ImGui.GetTextLineHeight() / 2f);
        canvas.AddText(pillCorner + new Vector2(padding, 0f), Palette.Packed(ink), standing.Text);
        var whereLeft = textLeft + pillWidth + padding;
        canvas.AddText(new Vector2(whereLeft, pillTop), Palette.Packed(Palette.Muted), Kit.Fitted(places.Where(entry), corner.X + width - whereLeft - padding));
        return clicked;
    }
}
