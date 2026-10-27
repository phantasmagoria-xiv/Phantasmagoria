using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;

namespace Phantasmagoria.Interop.Housing;

// The game account the local character plays on, as the game keeps it on the character. Zero until the character is drawn.
internal static unsafe class LocalAccount
{
    public static ulong Of(IObjectTable objects) =>
        objects.LocalPlayer is { } player && player.Address != nint.Zero ? (ulong)((Character*)player.Address)->AccountId : 0;
}
