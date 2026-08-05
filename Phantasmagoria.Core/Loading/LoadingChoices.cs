namespace Phantasmagoria.Core.Loading;

// How the service loads scenes: where downloads are kept, whether venues nearby are fetched ahead, how big the cache may
// grow and how many objects go into the world each frame. A new folder is taken up the next time the plugin loads,
// when what was kept in the old one is moved across.
public sealed record LoadingChoices(
    string? Folder = null,
    string? MovingTo = null,
    bool PreloadTheWard = true,
    int MostMegabytes = LoadingChoices.DefaultMegabytes,
    int ObjectsPerFrame = LoadingChoices.DefaultObjectsPerFrame)
{
    public const int DefaultMegabytes = 2048;
    public const int FewestMegabytes = 256;
    public const int MostAllowedMegabytes = 65536;
    public const int DefaultObjectsPerFrame = 16;
    public const int FewestObjectsPerFrame = 2;
    public const int MostObjectsPerFrame = 128;
    public const int LongestPath = 150;

    public static readonly LoadingChoices Default = new();

    // The folders kept under the cache folder, moved together.
    public static readonly IReadOnlyList<string> Kept = ["pictures", "models", "assets", "venues"];

    public string RootUnder(string configDirectory) => string.IsNullOrWhiteSpace(Folder) ? configDirectory : Folder;

    [System.Text.Json.Serialization.JsonIgnore]
    public long MostBytes => (long)MostMegabytes * 1024 * 1024;

    public LoadingChoices Tidied() => this with
    {
        MostMegabytes = Math.Clamp(MostMegabytes, FewestMegabytes, MostAllowedMegabytes),
        ObjectsPerFrame = Math.Clamp(ObjectsPerFrame, FewestObjectsPerFrame, MostObjectsPerFrame),
    };

    // Why a folder can't hold the cache, or null when it can. Penumbra has to reach the files inside it, so the path
    // stays short and plain.
    public static string? WhyNot(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "Choose a folder first.";
        }

        if (!Path.IsPathFullyQualified(path))
        {
            return "Use a full path, like D:\\Phantasmagoria.";
        }

        if (path.Length > LongestPath)
        {
            return $"That path is too long. Keep it under {LongestPath} characters.";
        }

        return path.Any(character => character > 127) ? "Use a path with plain letters only: Penumbra can't reach some other characters." : null;
    }
}
