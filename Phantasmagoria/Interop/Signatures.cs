namespace Phantasmagoria.Interop;

internal static class Signatures
{
    public const string EnvironmentStateCopy = "0F 10 42 08 0F 11 41 08 F2 0F 10 4A 18";
    public const string EnvironmentUpdate = "40 53 48 83 EC 30 48 8B 05 ?? ?? ?? ?? 48 8B D9 0F 29 74 24 ??";
    public const string EnvironmentTimeUpdate = "48 89 5C 24 ?? 57 48 83 EC 30 4C 8B 15 ?? ?? ?? ??";

    // Used instead of the copy while the game's own weather is changing (ffxiv_dx11 0x140069E80).
    public const string EnvironmentStateBlend = "48 89 5C 24 08 57 48 83 EC 40 8B 42 08 4C 8D 42 20 89 41 08";

    // The environment update's call into the weather renderer, whose lea names the renderer (ffxiv_dx11 0x140074D56).
    public const string WeatherRendererCall = "48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8D 8B E0 04 00 00";

    public const string SharedGroupCreate = "E8 ?? ?? ?? ?? 48 89 04 ?? C6 44";
    public const string SharedGroupDestroy = "48 89 5C 24 08 48 89 74 24 10 57 48 83 EC 20 48 8B 19 48 8B F9 48 8B F2";
    public const string SharedGroupStainSetup = "E8 ?? ?? ?? ?? 48 8B 8F ?? ?? ?? ?? 0F B6 47";

    public const string LightCreate = "48 ?? ?? ?? ?? 57 48 83 EC 20 49 8B D8 8B F9 ??";

    public const string StaticEffectPlay = "E8 ?? ?? ?? ?? B0 02 EB 02";
    public const string EffectResourceLoad = "E8 ?? ?? ?? ?? 48 8B 5C 24 ?? 48 85 C0 48 8B 6C 24";
}
