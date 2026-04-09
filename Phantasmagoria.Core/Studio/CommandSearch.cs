namespace Phantasmagoria.Core.Studio;

// Finds what was meant from a few typed letters. Every word typed must be found in the title. A title that starts
// with it ranks above one where it starts a later word, then one that merely holds it, then one that only has its
// letters in order from the start of a word. Among equals the shorter title wins, and after that the order the candidates were given in.
public static class CommandSearch
{
    private const int StartsTheTitle = 100;
    private const int StartsAWord = 70;
    private const int IsHeld = 40;
    private const int LettersInOrder = 10;

    public static int? Score(string query, string title)
    {
        var total = 0;
        foreach (var word in query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (ScoreOfWord(word, title) is not { } score)
            {
                return null;
            }

            total += score;
        }

        return total;
    }

    public static IReadOnlyList<T> Ranked<T>(string query, IEnumerable<T> candidates, Func<T, string> titleOf, int most)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [.. candidates.Take(most)];
        }

        return
        [
            .. candidates
                .Select((candidate, order) => (candidate, order, title: titleOf(candidate)))
                .Select(entry => (entry.candidate, entry.order, entry.title.Length, score: Score(query, entry.title)))
                .Where(entry => entry.score is not null)
                .OrderByDescending(entry => entry.score)
                .ThenBy(entry => entry.Length)
                .ThenBy(entry => entry.order)
                .Take(most)
                .Select(entry => entry.candidate),
        ];
    }

    private static int? ScoreOfWord(string word, string title)
    {
        var at = title.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        if (at == 0)
        {
            return StartsTheTitle;
        }

        while (at > 0)
        {
            if (!char.IsLetterOrDigit(title[at - 1]))
            {
                return StartsAWord;
            }

            var next = title.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase);
            if (next < 0)
            {
                return IsHeld;
            }

            at = next;
        }

        return HasLettersInOrder(word, title) ? LettersInOrder : null;
    }

    // Loose enough for "ppkn" to find Place Pumpkin, but the letters must set off from the start of a word.
    private static bool HasLettersInOrder(string word, string title)
    {
        for (var start = 0; start < title.Length; start++)
        {
            if ((start == 0 || !char.IsLetterOrDigit(title[start - 1])) && HasLettersInOrderFrom(start, word, title))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasLettersInOrderFrom(int start, string word, string title)
    {
        if (char.ToUpperInvariant(title[start]) != char.ToUpperInvariant(word[0]))
        {
            return false;
        }

        var found = 0;
        for (var index = start; index < title.Length && found < word.Length; index++)
        {
            if (char.ToUpperInvariant(title[index]) == char.ToUpperInvariant(word[found]))
            {
                found++;
            }
        }

        return found == word.Length;
    }
}
