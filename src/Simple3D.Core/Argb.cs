using System.Numerics;
using System.Runtime.CompilerServices;

namespace Simple3D.Core;

internal static class Argb
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte R(uint c) => (byte)(c >> 16);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte G(uint c) => (byte)(c >> 8);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static byte B(uint c) => (byte)c;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Pack(byte r, byte g, byte b) =>
        0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector3 Rgb(uint c) => new((c >> 16) & 255, (c >> 8) & 255, c & 255);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector4 Rgba(uint c) => new(R(c) / 255f, G(c) / 255f, B(c) / 255f, 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint Pack(Vector3 color)
    {
        color = Vector3.Clamp(color, Vector3.Zero, new Vector3(255));
        return 0xFF000000u | ((uint)color.X << 16) | ((uint)color.Y << 8) | (uint)color.Z;
    }
}
