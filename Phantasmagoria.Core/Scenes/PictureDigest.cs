using Google.Protobuf;

namespace Phantasmagoria.Core.Scenes;

// A picture is named by the SHA-256 of the PNG Lantern holds: 32 bytes on the wire, 64 lowercase hex digits here.
public static class PictureDigest
{
    private const int Length = 32;

    public static ByteString ToWire(string? digest) =>
        IsOne(digest) ? ByteString.CopyFrom(Convert.FromHexString(digest!)) : ByteString.Empty;

    public static string? FromWire(ByteString bytes) =>
        bytes.Length == Length ? Convert.ToHexStringLower(bytes.Span) : null;

    public static bool IsOne(string? digest) =>
        digest is { Length: Length * 2 } && digest.All(char.IsAsciiHexDigitLower);
}
