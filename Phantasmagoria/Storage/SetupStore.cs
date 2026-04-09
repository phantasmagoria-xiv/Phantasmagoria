using System.Text.Json;
using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Onboarding;

namespace Phantasmagoria.Storage;

internal sealed class SetupStore(string path, IPluginLog log)
{
    public SetupRecord Record { get; private set; } = Read(path, log);

    public void Finish()
    {
        if (Record.IsFinished)
        {
            return;
        }

        Record = Record with { IsFinished = true };
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(Record));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save that setup was finished; it will be offered again");
        }
    }

    private static SetupRecord Read(string path, IPluginLog log)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<SetupRecord>(File.ReadAllText(path)) ?? new SetupRecord() : new SetupRecord();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
        {
            log.Warning(failure, "Could not read whether setup was finished");
            return new SetupRecord();
        }
    }
}
