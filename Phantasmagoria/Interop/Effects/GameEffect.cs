// Layout ported from VFXEditor (MIT, https://github.com/0ceal0t/Dalamud-VFXEditor).

using System.Numerics;
using System.Runtime.InteropServices;

namespace Phantasmagoria.Interop.Effects;

[StructLayout(LayoutKind.Explicit)]
internal struct GameEffect
{
    [FieldOffset(0x38)] public byte Flags;
    [FieldOffset(0x50)] public Vector3 Position;
    [FieldOffset(0x60)] public Quaternion Rotation;
    [FieldOffset(0x70)] public Vector3 Scale;
}
