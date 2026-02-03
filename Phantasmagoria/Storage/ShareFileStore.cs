using Dalamud.Plugin.Services;
using Phantasmagoria.Core.Scenes;

namespace Phantasmagoria.Storage;

internal sealed class ShareFileStore(string folder, IPluginLog log)
{
    public const int LongestName = 64;
    private const string Extension = ".phm";

    public IReadOnlyList<string> Names()
    {
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, $"*{Extension}").Select(Path.GetFileNameWithoutExtension).OfType<string>().Order(StringComparer.OrdinalIgnoreCase)]
                : [];
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not list the saved share codes");
            return [];
        }
    }

    // A name is one file in the folder and can never lead out of it.
    public static string? NameFrom(string typed)
    {
        var name = typed.Trim();
        return name.Length is > 0 and <= LongestName
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && name.Trim('.').Length > 0
            ? name
            : null;
    }

    public bool Save(string name, string code)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(PathFor(name), code);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not save the share code {Name}", name);
            return false;
        }
    }

    public string? Load(string name)
    {
        try
        {
            var file = new FileInfo(PathFor(name));
            return file.Exists && file.Length <= ShareCode.LongestCode * 2L ? File.ReadAllText(file.FullName) : null;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            log.Warning(failure, "Could not read the share code {Name}", name);
            return null;
        }
    }

    private string PathFor(string name) => Path.Combine(folder, name + Extension);
}
