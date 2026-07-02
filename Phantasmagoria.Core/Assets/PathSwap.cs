using System.Text;

namespace Phantasmagoria.Core.Assets;

// A game model or material names the files it uses in a string table that other offsets point past. Swapping a name
// for one of the same length leaves every offset true, so a copy of a game file can be pointed at our own files.
public static class PathSwap
{
    public static byte[] Swapped(ReadOnlySpan<byte> file, string from, string to)
    {
        if (from.Length != to.Length || !to.All(char.IsAscii))
        {
            throw new ArgumentException("A path can only be swapped for another of the same length.");
        }

        var named = Encoding.ASCII.GetBytes(from + "\0");
        var at = file.IndexOf(named);
        if (at < 0 || file[(at + named.Length)..].IndexOf(named) >= 0)
        {
            throw new ArgumentException($"{from} is not named exactly once.");
        }

        if (at > 0 && file[at - 1] != 0)
        {
            throw new ArgumentException($"{from} is part of a longer name.");
        }

        var swapped = file.ToArray();
        Encoding.ASCII.GetBytes(to).CopyTo(swapped, at);
        return swapped;
    }

    // A name of exactly the given length, made from a prefix, a distinguishing stem and an ending, padded or cut to fit.
    public static string Fitted(string prefix, string stem, string ending, int length)
    {
        var room = length - prefix.Length - ending.Length;
        if (room < 8)
        {
            throw new ArgumentException("There is no room for a distinguishing name.");
        }

        var middle = stem.Length >= room ? stem[..room] : stem + new string('_', room - stem.Length);
        return prefix + middle + ending;
    }
}
