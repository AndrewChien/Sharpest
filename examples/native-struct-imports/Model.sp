using System;
using System.Runtime.InteropServices;

namespace Sharpest.Interop;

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

static class Native
{
    [DllImport("struct_math.dll", EntryPoint = "exchange", CharSet = CharSet.Unicode)]
    public static extern void Exchange(in Packet input, ref Packet target, out Packet previous);

    [DllImport("struct_math.dll", EntryPoint = "write_packet", CharSet = CharSet.Unicode)]
    public static extern void Write(out Packet output);

    [DllImport("struct_math.dll", EntryPoint = "copy_packets", CharSet = CharSet.Unicode)]
    public static extern int Copy(ReadOnlySpan<Packet> source, Span<Packet> destination, out Packet last);

    [DllImport("struct_math.dll", EntryPoint = "local_alias", CharSet = CharSet.Unicode)]
    public static extern int LocalAlias(in long stamp, in Header header, in Packet value, in WireKind kind);

    [DllImport("struct_math.dll", EntryPoint = "view_alias", CharSet = CharSet.Unicode)]
    public static extern int ViewAlias(ReadOnlySpan<Packet> first, in long stamp, in Header header,
        ReadOnlySpan<Packet> second, in Packet value, in WireKind kind);

    [DllImport("struct_math.dll", EntryPoint = "mixed", CharSet = CharSet.Unicode)]
    public static extern double Mixed(int seed, in Packet input, float scale, Span<Packet> destination,
        ReadOnlySpan<int> numbers, out Packet previous, ref double total, out byte marker);

    [DllImport("struct_math.dll", EntryPoint = "set_stamp", CharSet = CharSet.Unicode)]
    public static extern void SetStamp(ref Packet value, long stamp);
}

class Container { public Packet Value; }

public static class Scenario
{
    public static unsafe int Run()
    {
        Native.Write(out Packet input);
        if (input.Header.Version != 0x81 || input.Header.Kind != (WireKind)60000 ||
            input.Header.Count != 4000000000u || input.Stamp != 5000000000L || input.Unit != (char)0xd800 ||
            BitConverter.DoubleToUInt64Bits(input.Reading) != 0x7ff8123456789abcUL) return 1;
        Packet target = new() { Stamp = -5000000000L, Reading = -0.0 };
        Native.Exchange(in input, ref target, out Packet previous);
        if (target.Stamp != input.Stamp || previous.Stamp != -5000000000L ||
            BitConverter.DoubleToUInt64Bits(target.Reading) != 0x7ff8123456789abcUL ||
            BitConverter.DoubleToUInt64Bits(previous.Reading) != 0x8000000000000000UL) return 2;
        ref readonly Packet alias = ref input;
        if (Native.LocalAlias(in alias.Stamp, in input.Header, in alias, in input.Header.Kind) != 1) return 3;
        Packet[] source = { default, input, target, default };
        Packet[] destination = { default, default, default, default };
        if (Native.Copy(source.AsSpan(1, 2), destination.AsSpan(1, 2), out Packet last) != 2 ||
            last.Stamp != input.Stamp || destination[0].Stamp != 0 || destination[1].Stamp != input.Stamp ||
            destination[2].Header.Kind != (WireKind)60000 || destination[3].Stamp != 0) return 4;
        ReadOnlySpan<Packet> all = source;
        ReadOnlySpan<Packet> first = all[1..3];
        ReadOnlySpan<Packet> second = all[2..3];
        if (Native.ViewAlias(first, in second[0].Stamp, in second[0].Header, second,
            in second[0], in second[0].Header.Kind) != 1) return 5;
        if (Native.Copy(ReadOnlySpan<Packet>.Empty, Span<Packet>.Empty, out last) != 0 ||
            last.Stamp != 0 || last.Header.Count != 0) return 6;
        if (Native.Copy(first, destination.AsSpan(0, 1), out last) != 0 || last.Stamp != 0) return 7;
        Span<Packet> stack = stackalloc Packet[2];
        Native.SetStamp(ref stack[1], 7000000000L);
        if (stack[0].Stamp != 0 || stack[1].Stamp != 7000000000L) return 8;
        Container container = new() { Value = input };
        Native.SetStamp(ref container.Value, -7000000000L);
        if (container.Value.Stamp != -7000000000L || container.Value.Header.Kind != (WireKind)60000) return 9;
        Packet number = new() { Stamp = 17, Reading = 2.5 };
        int[] numbers = { 2, 9 };
        double total = 7;
        if (Native.Mixed(1, in number, 2.0f, destination.AsSpan(1, 1), numbers,
            out previous, ref total, out byte marker) != 15 || total != 15 || marker != 2 ||
            previous.Stamp != input.Stamp || destination[1].Stamp != 17 || destination[0].Stamp != 0 ||
            destination[2].Stamp != input.Stamp) return 10;
        Native.Write(out container.Value);
        if (container.Value.Stamp != 5000000000L) return 11;
        Native.Write(out _);
        return 0;
    }
}
