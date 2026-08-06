using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Loading;

namespace Phantasmagoria.Storage;

// The folder downloads are kept in: pictures, models, the files made from them for the game, and venue scenes. It may
// be moved, which happens as the plugin loads, before anything has a file in it open.
internal sealed class CacheFolder
{
    private readonly LoadingChoicesStore store;
    private readonly string configDirectory;
    private readonly IPluginLog log;
    private (long Bytes, int Files, DateTimeOffset At) measured;
    private bool isMeasuring;

    public CacheFolder(LoadingChoicesStore store, string configDirectory, IPluginLog log)
    {
        this.store = store;
        this.configDirectory = configDirectory;
        this.log = log;
        Choices = MoveIfAsked(store.Load());
        Root = Choices.RootUnder(configDirectory);
        Measure(trim: true);
    }

    public LoadingChoices Choices { get; private set; }

    // Where the cache is for as long as the plugin stays loaded.
    public string Root { get; }

    public string? LastProblem { get; private set; }

    public long Bytes => measured.Bytes;

    public int Files => measured.Files;

    public bool IsMeasuring => isMeasuring;

    public string PathOf(string kept) => Path.Combine(Root, kept);

    public void Change(LoadingChoices choices)
    {
        Choices = choices.Tidied();
        store.Save(Choices);
    }

    // Counts what is kept, away from the frame. As the plugin loads, before any of it is in use, the files used longest
    // ago are trimmed until it is under the limit. Venue scenes are small and stay.
    public void Measure(bool trim = false)
    {
        if (isMeasuring)
        {
            return;
        }

        isMeasuring = true;
        var limit = trim ? Choices.MostBytes : long.MaxValue;
        _ = Task.Run(() =>
        {
            try
            {
                var files = Kept().Select(path => new FileInfo(path)).Where(file => file.Exists).ToList();
                var total = files.Sum(file => file.Length);
                foreach (var oldest in files.Where(file => file.Directory?.Name != "venues").OrderBy(file => file.LastAccessTimeUtc > file.LastWriteTimeUtc ? file.LastAccessTimeUtc : file.LastWriteTimeUtc))
                {
                    if (total <= limit)
                    {
                        break;
                    }

                    total -= oldest.Length;
                    files.Remove(oldest);
                    oldest.Delete();
                }

                measured = (total, files.Count, DateTimeOffset.UtcNow);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                log.Warning(failure, "Could not measure the cache folder");
            }
            finally
            {
                isMeasuring = false;
            }
        });
    }

    // Takes everything out of the cache. What a scene still needs is fetched again.
    public void Empty()
    {
        _ = Task.Run(() =>
        {
            foreach (var file in Kept())
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
                {
                    log.Debug(failure, "Could not delete {File}. It is probably in use", file);
                }
            }

            Measure();
        });
    }

    private IEnumerable<string> Kept() =>
        LoadingChoices.Kept.Select(PathOf).Where(Directory.Exists).SelectMany(folder => Directory.EnumerateFiles(folder));

    private LoadingChoices MoveIfAsked(LoadingChoices choices)
    {
        if (choices.MovingTo is not { } wanted)
        {
            return choices;
        }

        var from = choices.RootUnder(configDirectory);
        var moved = choices with { Folder = wanted, MovingTo = null };
        try
        {
            Directory.CreateDirectory(wanted);
            foreach (var kept in LoadingChoices.Kept)
            {
                var (source, target) = (Path.Combine(from, kept), Path.Combine(wanted, kept));
                if (!Directory.Exists(source) || string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                Directory.CreateDirectory(target);
                foreach (var file in Directory.EnumerateFiles(source))
                {
                    File.Move(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
                }

                Directory.Delete(source, recursive: true);
            }

            log.Information("The cache moved to {Folder}", wanted);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "The cache could not be moved to {Folder}. It stays where it was", wanted);
            LastProblem = $"The cache couldn't be moved to {wanted}: {failure.Message}";
            moved = choices with { MovingTo = null };
        }

        store.Save(moved);
        return moved;
    }
}
