using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Interop.Assets;

// Our own files reach the game through Penumbra: a temporary mod points new game paths at files in our folder. It is
// set only while a scene needs it and taken away when the scene goes, so nothing is left behind outside the venue.
internal sealed class PenumbraLink(IDalamudPluginInterface plugin, IPluginLog log) : IDisposable
{
    private const string Tag = "Phantasmagoria";
    private const int Priority = 99;
    private const int Success = 0;
    private const int MajorVersion = 5;

    private readonly ICallGateSubscriber<(int Major, int Minor)> version = plugin.GetIpcSubscriber<(int, int)>("Penumbra.ApiVersion.V5");
    private readonly ICallGateSubscriber<string, Dictionary<string, string>, string, int, int> add =
        plugin.GetIpcSubscriber<string, Dictionary<string, string>, string, int, int>("Penumbra.AddTemporaryModAll.V5");
    private readonly ICallGateSubscriber<string, int, int> remove = plugin.GetIpcSubscriber<string, int, int>("Penumbra.RemoveTemporaryModAll.V5");
    private Dictionary<string, string> redirected = [];

    private static readonly TimeSpan AskedAgainAfter = TimeSpan.FromSeconds(5);
    private (bool Available, DateTimeOffset At) known;

    // Asked at most every few seconds, since Penumbra may be turned on or off while the game runs.
    public bool IsAvailable
    {
        get
        {
            var now = DateTimeOffset.UtcNow;
            if (now - known.At > AskedAgainAfter)
            {
                known = (Ask(), now);
            }

            return known.Available;
        }
    }

    private bool Ask()
    {
        try
        {
            return version.InvokeFunc().Major == MajorVersion;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public bool IsServing(string gamePath) => redirected.ContainsKey(gamePath);

    // Game path to file on disk. The whole set is given each time; an empty set takes the mod away.
    public bool Redirect(IReadOnlyDictionary<string, string> files)
    {
        if (files.Count == redirected.Count && files.All(pair => redirected.GetValueOrDefault(pair.Key) == pair.Value))
        {
            return true;
        }

        try
        {
            if (files.Count == 0)
            {
                remove.InvokeFunc(Tag, Priority);
                redirected = [];
                return true;
            }

            var wanted = new Dictionary<string, string>(files);
            var result = add.InvokeFunc(Tag, wanted, string.Empty, Priority);
            if (result != Success)
            {
                log.Warning("Penumbra refused our files with {Result}", result);
                return false;
            }

            redirected = wanted;
            return true;
        }
        catch (Exception failure)
        {
            log.Warning(failure, "Penumbra could not be asked to serve our files");
            return false;
        }
    }

    public void Dispose() => Redirect(new Dictionary<string, string>());
}
