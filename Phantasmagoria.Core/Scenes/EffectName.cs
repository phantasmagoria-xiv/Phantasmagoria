using System.Text.RegularExpressions;

namespace Phantasmagoria.Core.Scenes;

public enum EffectFamily
{
    Common,
    GroundMarker,
}

// A shared effect is a family and a name. The file path is always rebuilt locally, so a tableau cannot point at an arbitrary file.
public readonly partial record struct EffectName(EffectFamily Family, string Name)
{
    private const string Extension = ".avfx";

    public string Path => $"{FolderOf(Family)}{Name}{Extension}";

    public static EffectName? FromPath(string path) =>
        Named(EffectFamily.Common, path) ?? Named(EffectFamily.GroundMarker, path);

    public static bool IsPlain(string name) => PlainName().IsMatch(name);

    private static EffectName? Named(EffectFamily family, string path)
    {
        var folder = FolderOf(family);
        if (!path.StartsWith(folder, StringComparison.Ordinal) || !path.EndsWith(Extension, StringComparison.Ordinal))
        {
            return null;
        }

        var name = path[folder.Length..^Extension.Length];
        return IsPlain(name) ? new EffectName(family, name) : null;
    }

    private static string FolderOf(EffectFamily family) =>
        family == EffectFamily.GroundMarker ? "vfx/omen/eff/" : "vfx/common/eff/";

    [GeneratedRegex("^[a-z0-9_]+(/[a-z0-9_]+)*$")]
    private static partial Regex PlainName();
}
