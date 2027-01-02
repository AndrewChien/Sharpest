using System;
using System.Runtime.InteropServices;

namespace Sharpest.Native;

public enum WireKind : ushort { None, Ready }

[StructLayout(LayoutKind.Sequential)]
public struct Header
{
    public byte Version;
    public WireKind Kind;
    public uint Count;
}

[StructLayout(LayoutKind.Sequential)]
public struct Packet
{
    public Header Header;
    public double Reading;
    public long Stamp;
    public char Unit;
}

[StructLayout(LayoutKind.Sequential)]
public struct Bytes
{
    public byte First;
    public byte Last;
}

[StructLayout(LayoutKind.Sequential)]
public struct Small
{
    public byte Tag;
    public ushort Value;
    public byte Tail;
}

public static class Api
{
    public static void Exchange(in Packet input, ref Packet target, out Packet previous)
    {
        previous = target;
        target = input;
    }

    public static int Copy(ReadOnlySpan<Packet> source, Span<Packet> destination, out Packet last)
    {
        last = default;
        if (destination.Length < source.Length) return 0;
        for (int i = 0; i < source.Length; i++) destination[i] = source[i];
        if (source.Length != 0) last = source[source.Length - 1];
        return source.Length;
    }

    public static long Shared(in Packet packet, in long stamp, ReadOnlySpan<Packet> values)
        => packet.Stamp + stamp + values[0].Stamp;

    public static void Narrow(in long stamp, ref Packet target) => target.Stamp = stamp;

    public static void Write(out Bytes first, out Small second)
    {
        first = new() { First = 0x11, Last = 0x22 };
        second = new() { Tag = 0x33, Value = 0x4455, Tail = 0x66 };
    }

    public static unsafe int PacketSize() => sizeof(Packet);
}
