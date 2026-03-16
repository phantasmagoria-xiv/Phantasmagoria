using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Studio;

namespace Phantasmagoria.Storage;

internal sealed class StudioLayoutStore(string path, IPluginLog log)
{
    private bool hasUnsavedChanges;

    public StudioLayout Layout { get; private set; } = Read(path, log);

    public void Change(Func<StudioLayout, StudioLayout> change)
    {
        var changed = change(Layout);
        if (changed != Layout)
        {
            (Layout, hasUnsavedChanges) = (changed, true);
        }
    }

    public void PersistChanges()
    {
        if (!hasUnsavedChanges)
        {
            return;
        }

        hasUnsavedChanges = false;
        try
        {
            File.WriteAllText(path, Layout.ToJson());
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the studio layout");
        }
    }

    private static StudioLayout Read(string path, IPluginLog log)
    {
        try
        {
            return File.Exists(path) ? StudioLayout.FromJson(File.ReadAllText(path)) : StudioLayout.Default;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not read the studio layout");
            return StudioLayout.Default;
        }
    }
}
