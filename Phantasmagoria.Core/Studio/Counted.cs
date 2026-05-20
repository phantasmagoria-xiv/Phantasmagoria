namespace Phantasmagoria.Core.Studio;

// A count said with its noun: "1 light", "3 lights".
public static class Counted
{
    public static string Of(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    public static string WasOrWere(int count) => count == 1 ? "was" : "were";
}
