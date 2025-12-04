namespace Phantasmagoria.Interop;

internal static class Signatures
{
    public const string EnvironmentStateCopy = "0F 10 42 08 0F 11 41 08 F2 0F 10 4A 18";
    public const string EnvironmentUpdate = "40 53 48 83 EC 30 48 8B 05 ?? ?? ?? ?? 48 8B D9 0F 29 74 24 ??";
    public const string EnvironmentTimeUpdate = "48 89 5C 24 ?? 57 48 83 EC 30 4C 8B 15 ?? ?? ?? ??";

    public const string LightCreate = "48 ?? ?? ?? ?? 57 48 83 EC 20 49 8B D8 8B F9 ??";

    public const string StaticEffectPlay = "E8 ?? ?? ?? ?? B0 02 EB 02";
}
