using Dalamud.Game.Gui.Dtr;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Consent;
using Phantasmagoria.Net;

namespace Phantasmagoria.Ui;

// The always-visible sign in the server info bar that a troupe is, or would like to be, changing what the player sees.
internal sealed class PlaybillEntry : IDisposable
{
    private const string Title = "Phantasmagoria";

    private readonly IFramework framework;
    private readonly ConsentGate consent;
    private readonly IDtrBarEntry entry;
    private Visit? described;

    public PlaybillEntry(IDtrBar bar, IFramework framework, ConsentGate consent, Action openPlaybill)
    {
        this.framework = framework;
        this.consent = consent;
        entry = bar.Get(Title);
        entry.Shown = false;
        entry.OnClick = _ => openPlaybill();
        framework.Update += Describe;
    }

    public void Dispose()
    {
        framework.Update -= Describe;
        entry.Remove();
    }

    private void Describe(IFramework _)
    {
        var visit = consent.Visit;
        if (visit == described)
        {
            return;
        }

        described = visit;
        entry.Shown = visit is not null;
        if (visit is null)
        {
            return;
        }

        entry.Text = visit.Attendance switch
        {
            Attendance.Joined => visit.IsOnThePremises ? $"Show: {visit.VenueName}" : $"In view: {visit.VenueName}",
            Attendance.Asked => $"{visit.TroupeName} asks to join",
            _ => $"Show off: {visit.VenueName}",
        };
        entry.Tooltip = $"{PlaybillWindow.Introduce(visit)}. Click for the playbill.";
    }
}
