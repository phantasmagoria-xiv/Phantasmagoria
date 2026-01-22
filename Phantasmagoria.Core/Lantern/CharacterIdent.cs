using System.Security.Cryptography;
using System.Text;

namespace Phantasmagoria.Core.Lantern;

// How Lantern knows a character: a digest it cannot turn back into a name or an id.
public static class CharacterIdent
{
    public static string Of(ulong contentId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"phantasmagoria-character|{contentId}")));
}
