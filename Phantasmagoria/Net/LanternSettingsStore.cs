using System.Text.Json;
using Dalamud.Plugin.Services;

namespace Phantasmagoria.Net;

internal sealed record LanternSettings(string ServerAddress, string? RefreshSecret, bool EditLive = true, bool VouchForHouses = false)
{
    public static readonly LanternSettings Default = new("https://phantasmagoria.kaliya.io", null);
}

internal sealed class LanternSettingsStore(string path, IPluginLog log)
{
    public LanternSettings Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<LanternSettings>(File.ReadAllText(path)) ?? LanternSettings.Default : LanternSettings.Default;
        }
        catch (Exception failure) when (failure is IOException or JsonException)
        {
            log.Warning(failure, "Could not read the Lantern settings");
            return LanternSettings.Default;
        }
    }

    public void Save(LanternSettings settings)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(settings));
        }
        catch (IOException failure)
        {
            log.Warning(failure, "Could not save the Lantern settings");
        }
    }
}
