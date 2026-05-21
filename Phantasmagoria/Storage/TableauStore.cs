using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Storage;

internal sealed class TableauStore(string folder, IPluginLog log)
{
    public Scene Load(string stageKey)
    {
        var path = PathFor(stageKey);
        if (!File.Exists(path))
        {
            return Scene.Empty;
        }

        Scene? scene;
        try
        {
            scene = TableauCodec.FromJson(File.ReadAllText(path));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            log.Warning(failure, "Could not open the tableau for {Stage}", stageKey);
            return Scene.Empty;
        }

        if (scene is null)
        {
            log.Warning("The tableau for {Stage} could not be read and was ignored", stageKey);
        }

        return scene ?? Scene.Empty;
    }

    public void Save(string stageKey, Scene scene)
    {
        try
        {
            if (scene.IsEmpty)
            {
                File.Delete(PathFor(stageKey));
                return;
            }

            Directory.CreateDirectory(folder);
            File.WriteAllText(PathFor(stageKey), TableauCodec.ToJson(scene));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the tableau for {Stage}", stageKey);
        }
    }

    private string PathFor(string stageKey) => Path.Combine(folder, $"{stageKey}.json");
}
