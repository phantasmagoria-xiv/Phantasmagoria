namespace Phantasmagoria.Core.Studio;

// What the status line says when an edit left locked items as they were.
public static class LockedItems
{
    public static string Skipped(int count) => count == 1 ? "1 locked item was skipped." : $"{count} locked items were skipped.";

    public static string With(string said, int skipped) => skipped > 0 ? $"{said} {Skipped(skipped)}" : said;
}
