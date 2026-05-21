using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Net;
using Phantasmagoria.Ui.Theme;
using Phantasmagoria.Ui.Widgets;

namespace Phantasmagoria.Ui;

// A guest's way to tell Lantern's operators that a venue shows something it should not.
internal sealed class VenueReport(LanternLink link)
{
    private sealed record Answer(Guid VenueId, bool WasTaken, string Words);

    private static readonly string[] CategoryLabels = [.. VenueReports.Categories.Select(category => category.Label)];

    private Guid writingAbout;
    private bool isWriting;
    private bool isSending;
    private int category;
    private string remarks = string.Empty;
    private Answer? answer;

    public void Draw(Visit visit)
    {
        if (writingAbout != visit.VenueId)
        {
            (writingAbout, isWriting, category, remarks) = (visit.VenueId, false, 0, string.Empty);
        }

        using var id = ImRaii.PushId("report");
        if (!isWriting)
        {
            if (Kit.IconTextButton(FontAwesomeIcon.Flag, "Report this venue", "Tell the people who run Lantern that this venue shows something it should not.", isSending ? "Sending your report…" : null))
            {
                (isWriting, answer) = (true, null);
            }
        }
        else
        {
            DrawTheForm(visit);
        }

        if (answer is { } given && given.VenueId == visit.VenueId)
        {
            Kit.Notice(
                given.WasTaken ? FontAwesomeIcon.CheckCircle : FontAwesomeIcon.ExclamationTriangle,
                given.Words,
                given.WasTaken ? Palette.Good : Palette.Caution);
        }
    }

    private void DrawTheForm(Visit visit)
    {
        Kit.Heading($"Report {visit.VenueName}");
        ImGui.SetNextItemWidth(-float.Epsilon);
        ImGui.Combo("##category", ref category, CategoryLabels, CategoryLabels.Length);
        ImGui.InputTextMultiline(
            "##remarks",
            ref remarks,
            VenueReports.MostRemarkLength,
            new System.Numerics.Vector2(-float.Epsilon, ImGui.GetTextLineHeight() * 4f));
        Kit.Muted($"Describe what happened, if you want to. {remarks.Length} of {VenueReports.MostRemarkLength} characters.");
        if (Kit.IconTextButton(FontAwesomeIcon.PaperPlane, "Send report", "The report goes to the people who run Lantern, with your account's handle so they can follow up.", colour: Palette.Base, fill: Palette.Bad))
        {
            Send(visit.VenueId, VenueReports.Categories[category].OnTheWire, VenueReports.Remarks(remarks));
            (isWriting, remarks) = (false, string.Empty);
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            isWriting = false;
        }
    }

    private void Send(Guid venueId, string reportedFor, string? said)
    {
        isSending = true;
        link.Do(async (lantern, cancellation) =>
        {
            try
            {
                await lantern.ReportVenueAsync(venueId, reportedFor, said, cancellation);
                answer = new Answer(venueId, true, "Your report was sent. One of the people who run Lantern will look at it.");
            }
            catch (Exception refusal) when (refusal is LanternException or HttpRequestException)
            {
                answer = new Answer(venueId, false, VenueReports.Reason(refusal.Message));
            }
            finally
            {
                isSending = false;
            }
        });
    }
}
