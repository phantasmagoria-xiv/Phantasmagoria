namespace Phantasmagoria.Core.Lantern;

// How the plugin reaches a stage's live line and how long it waits before calling again.
public static class LiveLine
{
    public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(30);

    // Live edits Lantern refused wait this long before they are offered again, and twice as long each time after.
    public static readonly TimeSpan FirstWaitAfterARefusal = TimeSpan.FromSeconds(1);

    public static TimeSpan After(TimeSpan retry) => retry * 2 < LongestRetry ? retry * 2 : LongestRetry;

    public static Uri AddressOf(string serverAddress)
    {
        var address = new UriBuilder(new Uri(new Uri(serverAddress.TrimEnd('/') + "/"), "v1/live"));
        address.Scheme = address.Scheme == Uri.UriSchemeHttps ? Uri.UriSchemeWss : Uri.UriSchemeWs;
        return address.Uri;
    }
}
