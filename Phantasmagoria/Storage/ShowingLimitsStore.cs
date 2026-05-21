using System.Text.Json;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Storage;

internal sealed class ShowingLimitsStore(string path, IPluginLog log)
{
    public ShowingLimits Load()
    {
        try
        {
            return File.Exists(path) ? (JsonSerializer.Deserialize<ShowingLimits>(File.ReadAllText(path)) ?? ShowingLimits.Everything).Tidied() : ShowingLimits.Everything;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning(failure, "Could not read the limits on what is shown. Everything is shown");
            return ShowingLimits.Everything;
        }
    }

    public void Save(ShowingLimits limits)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(limits));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the limits on what is shown");
        }
    }
}
