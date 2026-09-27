using System.Text.RegularExpressions;
using Phantasmagoria.Core.Effects;

namespace Phantasmagoria.Core.Scenes;

public enum EffectFamily
{
    Common,
    GroundMarker,
    Zone,
}

// A shared effect is a family and a name. The file path is always rebuilt locally, so a tableau cannot point at an arbitrary file.
public readonly partial record struct EffectName(EffectFamily Family, string Name)
{
    private const string Extension = ".avfx";

    // A zone's effects sit all over the zones' own folders, so a zone effect's name is its path within one of these.
    private static readonly string[] ZoneRoots = ["bg/", "bgcommon/"];

    public string Path => $"{FolderOf(Family)}{Name}{Extension}";

    public static EffectName? FromPath(string path) =>
        Named(EffectFamily.Common, path) ?? Named(EffectFamily.GroundMarker, path) ?? Named(EffectFamily.Zone, path);

    public static bool IsPlain(string name) => PlainName().IsMatch(name);

    public static bool IsPlain(EffectFamily family, string name) => family switch
    {
        EffectFamily.Zone => IsPlain(name) && ZoneRoots.Any(root => name.StartsWith(root, StringComparison.Ordinal)),
        _ => IsPlain(name),
    };

    private static EffectName? Named(EffectFamily family, string path)
    {
        var folder = FolderOf(family);
        if (!path.StartsWith(folder, StringComparison.Ordinal) || !path.EndsWith(Extension, StringComparison.Ordinal))
        {
            return null;
        }

        var name = path[folder.Length..^Extension.Length];
        return IsPlain(family, name) ? new EffectName(family, name) : null;
    }

    private static string FolderOf(EffectFamily family) => family switch
    {
        EffectFamily.GroundMarker => "vfx/omen/eff/",
        EffectFamily.Zone => string.Empty,
        _ => "vfx/common/eff/",
    };

    [GeneratedRegex("^[a-z0-9_]+(/[a-z0-9_]+)*$")]
    private static partial Regex PlainName();
}
