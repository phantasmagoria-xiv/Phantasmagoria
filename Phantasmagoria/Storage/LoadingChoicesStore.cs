using System.Text.Json;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Loading;

namespace Phantasmagoria.Storage;

internal sealed class LoadingChoicesStore(string path, IPluginLog log)
{
    public LoadingChoices Load()
    {
        try
        {
            return File.Exists(path) ? (JsonSerializer.Deserialize<LoadingChoices>(File.ReadAllText(path)) ?? LoadingChoices.Default).Tidied() : LoadingChoices.Default;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning(failure, "Could not read the loading choices. The usual ones are used");
            return LoadingChoices.Default;
        }
    }

    public void Save(LoadingChoices choices)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(choices.Tidied()));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the loading choices");
        }
    }
}
