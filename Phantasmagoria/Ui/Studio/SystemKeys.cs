using System.Runtime.InteropServices;

namespace Phantasmagoria.Ui.Studio;

// Dalamud only passes mouse buttons and Esc to ImGui while a plugin window has them, so what happens in the world is read from the system.
internal static partial class SystemKeys
{
    public const int LeftMouseButton = 0x01;
    public const int RightMouseButton = 0x02;
    public const int Escape = 0x1B;

    private const int HeldBit = 0x8000;

    public static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & HeldBit) != 0;

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);
}
