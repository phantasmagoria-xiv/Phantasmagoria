using System.Text.Json;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Lantern;

namespace Phantasmagoria.Storage;

internal sealed class SharedCopyStore(string folder, IPluginLog log)
{
    public SharedCopy? Load(string stageKey)
    {
        try
        {
            var path = PathFor(stageKey);
            return File.Exists(path) ? JsonSerializer.Deserialize<SharedCopy>(File.ReadAllText(path)) : null;
        }
        catch (Exception failure) when (failure is IOException or JsonException)
        {
            log.Warning(failure, "The sharing record for {Stage} could not be read and was ignored", stageKey);
            return null;
        }
    }

    public void Save(string stageKey, SharedCopy? copy)
    {
        try
        {
            if (copy is null)
            {
                File.Delete(PathFor(stageKey));
                return;
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(PathFor(stageKey), JsonSerializer.Serialize(copy));
        }
        catch (IOException failure)
        {
            log.Warning(failure, "Could not save the sharing record for {Stage}", stageKey);
        }
    }

    private string PathFor(string stageKey) => Path.Combine(folder, $"{stageKey}.shared.json");
}
