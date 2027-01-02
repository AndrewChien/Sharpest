using System;
using System.Runtime.InteropServices;

namespace Sharpest.NativeValues;

[StructLayout(LayoutKind.Sequential)]
public struct Tiny { public float Reading; }

[StructLayout(LayoutKind.Sequential)]
public struct Header { public byte Version; public ushort Kind; }

[StructLayout(LayoutKind.Sequential)]
public struct Packet { public Header Header; public double Reading; public long Stamp; public char Unit; }

static class Native
{
    [DllImport("value_math.dll", EntryPoint="echo_tiny")]
    public static extern Tiny EchoTiny(Tiny value);
    [DllImport("value_math.dll", EntryPoint="echo_packet", CharSet=CharSet.Unicode)]
    public static extern Packet EchoPacket(Packet value);
    [DllImport("value_math.dll", EntryPoint="make_packet", CharSet=CharSet.Unicode)]
    public static extern Packet MakePacket();
    [DllImport("value_math.dll", EntryPoint="mix", CharSet=CharSet.Unicode)]
    public static extern Packet Mix(int first, float second, Tiny tiny, double fourth, Packet value,
        ReadOnlySpan<int> values, ref Packet target, out Tiny previous);
    [DllImport("value_math.dll", EntryPoint="consume", CharSet=CharSet.Unicode)]
    public static extern void Consume(Packet value);
    [DllImport("value_math.dll", EntryPoint="stamp", CharSet=CharSet.Unicode)]
    public static extern long Stamp(Packet value);
}

public static class Api
{
    public static unsafe Tiny EchoTiny(Tiny value) => Native.EchoTiny(value);
    public static unsafe Packet EchoPacket(Packet value) => Native.EchoPacket(value);
    public static Packet Snapshot(Packet value, ref Packet target) { target.Stamp=99; return value; }
    public static unsafe Packet Mix(int first, float second, Tiny tiny, double fourth, Packet value,
        ReadOnlySpan<int> values, ref Packet target, out Tiny previous)
        => Native.Mix(first,second,tiny,fourth,value,values,ref target,out previous);

    public static unsafe int Run()
    {
        Tiny tiny=new(){Reading=BitConverter.UInt32BitsToSingle(0x7fc12345u)};
        if(BitConverter.SingleToUInt32Bits(EchoTiny(tiny).Reading)!=0x7fc12345u)return 1;
        Packet packet=Native.MakePacket();
        if(packet.Header.Version!=0x81 || packet.Header.Kind!=60000 || packet.Stamp!=-5000000000L || packet.Unit!=(char)0xd800)return 2;
        if(BitConverter.DoubleToUInt64Bits(packet.Reading)!=0x8000000000000000UL)return 3;
        Packet echoed=EchoPacket(packet);
        if(echoed.Stamp!=packet.Stamp || echoed.Header.Kind!=60000)return 4;
        Native.Consume(packet);
        if(Native.Stamp(packet)!=-5000000000L)return 5;
        Packet saved=Snapshot(packet,ref packet);
        if(saved.Stamp!=-5000000000L || packet.Stamp!=99)return 6;
        int[] values={7,11};
        Packet mixed=Mix(17,2.5f,tiny,-3.25,saved,values,ref packet,out Tiny previous);
        if(mixed.Stamp!=-5000000000L || packet.Stamp!=18 || BitConverter.SingleToUInt32Bits(previous.Reading)!=0x7fc12345u)return 7;
        Packet[] results={EchoPacket(mixed),Native.MakePacket()};
        return results[0].Header.Kind==60000 && results[1].Stamp==-5000000000L ? 0 : 8;
    }
}
