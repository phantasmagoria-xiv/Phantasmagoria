using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Capabilities;
using Phantasmagoria.Core.Lantern;
using Phantasmagoria.Core.Scenes;
using Phantasmagoria.Interop.Staging;

namespace Phantasmagoria.Net;

// While the player stands on a venue's stage, tells Lantern once a minute what this computer could show there and
// why not the rest, so its hosts can see what their audience sees. Counts only: no character, no item, no account.
internal sealed class ClientReporter : IDisposable
{
    private const string GameVersionFileName = "ffxivgame.ver";
    private const string Unknown = "unknown";

    private readonly IFramework framework;
    private readonly LanternLink link;
    private readonly TableauSharing sharing;
    private readonly ConsentGate consent;
    private readonly SceneRealiser realiser;
    private readonly CapabilityRegistry capabilities;
    private readonly ReportCadence cadence = ReportCadence.EveryMinute();
    private readonly string pluginVersion = typeof(ClientReporter).Assembly.GetName().Version?.ToString() ?? Unknown;
    private readonly string gameVersion = GameVersion();

    public ClientReporter(IFramework framework, LanternLink link, TableauSharing sharing, ConsentGate consent, SceneRealiser realiser, CapabilityRegistry capabilities)
    {
        this.framework = framework;
        this.link = link;
        this.sharing = sharing;
        this.consent = consent;
        this.realiser = realiser;
        this.capabilities = capabilities;
        framework.Update += OnFrameworkUpdate;
    }

    public void Dispose() => framework.Update -= OnFrameworkUpdate;

    private void OnFrameworkUpdate(IFramework _)
    {
        var venue = link is { State: LinkState.Linked, CharacterIsAdded: true } ? sharing.VenueHere : null;
        var now = DateTimeOffset.UtcNow;
        if (!cadence.IsDue(venue is null ? null : $"{venue.VenueId}/{venue.StageName}", now) || venue is null)
        {
            return;
        }

        cadence.Sent(now);
        var whole = sharing.Stage is not null ? realiser.Editor.Current : Scene.Empty;
        var report = ClientReport.Of(
            venue.StageName,
            pluginVersion,
            gameVersion,
            consent.IsJoined,
            whole,
            consent.Book.Grants,
            capabilities.All,
            realiser.Limiter.Skipped,
            realiser.Limiter.SkippedForDistance);
        link.DoQuietly((lantern, cancellation) => lantern.ReportWhatIsShownAsync(venue.VenueId, report, cancellation));
    }

    private static string GameVersion()
    {
        try
        {
            var folder = Path.GetDirectoryName(Environment.ProcessPath);
            var file = folder is null ? null : Path.Combine(folder, GameVersionFileName);
            return file is not null && File.Exists(file) ? File.ReadAllText(file).Trim() : Unknown;
        }
        catch (IOException)
        {
            return Unknown;
        }
        catch (UnauthorizedAccessException)
        {
            return Unknown;
        }
    }
}
