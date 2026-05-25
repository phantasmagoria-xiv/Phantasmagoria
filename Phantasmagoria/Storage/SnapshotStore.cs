using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Storage;

// Each stage's snapshots in a file of their own, read when the stage is first asked for.
internal sealed class SnapshotStore(string folder, IPluginLog log)
{
    private (string Stage, SnapshotLibrary Library)? open;

    public SnapshotLibrary LibraryOf(string stageKey)
    {
        if (open is not { } held || held.Stage != stageKey)
        {
            open = held = (stageKey, Read(stageKey));
        }

        return held.Library;
    }

    public bool Persist(string stageKey)
    {
        try
        {
            var library = LibraryOf(stageKey);
            if (library.Snapshots.Count == 0)
            {
                File.Delete(PathFor(stageKey));
                return true;
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(PathFor(stageKey), library.ToJson());
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the snapshots of {Stage}", stageKey);
            return false;
        }
    }

    private SnapshotLibrary Read(string stageKey)
    {
        try
        {
            return File.Exists(PathFor(stageKey)) ? SnapshotLibrary.FromJson(File.ReadAllText(PathFor(stageKey))) : new SnapshotLibrary();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not read the snapshots of {Stage}", stageKey);
            return new SnapshotLibrary();
        }
    }

    private string PathFor(string stageKey) => Path.Combine(folder, $"{stageKey}.json");
}
