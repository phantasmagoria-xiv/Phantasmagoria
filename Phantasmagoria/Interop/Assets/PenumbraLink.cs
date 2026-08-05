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
    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> byOwner = [];
    private Dictionary<string, string> redirected = [];

    private static readonly TimeSpan AskedAgainAfter = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RedirectedAtMostEvery = TimeSpan.FromMilliseconds(200);
    private DateTimeOffset redirectedAt;
    private bool isPending;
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

    // Game path to file on disk. Each owner gives its whole set each time. Once every set is empty the mod goes. Every
    // change makes Penumbra rebuild its collections, so while files arrive one after another they are handed over a few
    // times a second at most, not once each.
    public void Serve(string owner, IReadOnlyDictionary<string, string> files)
    {
        if (!byOwner.TryGetValue(owner, out var held) || !Same(held, files))
        {
            byOwner[owner] = files;
            isPending = true;
        }

        var now = DateTimeOffset.UtcNow;
        var emptied = byOwner.Values.All(set => set.Count == 0);
        if (!isPending || (!emptied && now - redirectedAt < RedirectedAtMostEvery))
        {
            return;
        }

        var all = new Dictionary<string, string>();
        foreach (var (gamePath, file) in byOwner.Values.SelectMany(set => set))
        {
            all[gamePath] = file;
        }

        (isPending, redirectedAt) = (false, now);
        Redirect(all);
    }

    private static bool Same(IReadOnlyDictionary<string, string> held, IReadOnlyDictionary<string, string> files) =>
        ReferenceEquals(held, files) || (held.Count == files.Count && files.All(pair => held.TryGetValue(pair.Key, out var file) && file == pair.Value));

    private void Redirect(Dictionary<string, string> files)
    {
        if (files.Count == redirected.Count && files.All(pair => redirected.GetValueOrDefault(pair.Key) == pair.Value))
        {
            return;
        }

        try
        {
            if (files.Count == 0)
            {
                remove.InvokeFunc(Tag, Priority);
                redirected = [];
                return;
            }

            var result = add.InvokeFunc(Tag, files, string.Empty, Priority);
            if (result != Success)
            {
                log.Warning("Penumbra refused our files with {Result}", result);
                isPending = true;
                return;
            }

            redirected = files;
        }
        catch (Exception failure)
        {
            log.Warning(failure, "Penumbra could not be asked to serve our files");
            isPending = true;
        }
    }

    public void Dispose()
    {
        byOwner.Clear();
        Redirect([]);
    }
}
