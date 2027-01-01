using System;
using System.Collections.Generic;

enum State : sbyte { Done = 7, Failed = -7, Ready = 0, Alias = Ready }
enum WireCode : ulong { High = ulong.MaxValue, Low = 0, Middle = 9223372036854775808ul }

static class Program
{
    static int Find<T>(in T[] values, T needle) where T : unmanaged
    {
        return Array.BinarySearch(values, needle);
    }

    static int Main()
    {
        State[] values = { State.Done, State.Failed, State.Ready };
        Array.Sort(values);
        if (values[0] != State.Failed || Find(in values, State.Alias) != 1) return 1;
        if (Array.BinarySearch(values, (State)2) != ~2) return 2;

        List<State> window = new(8) { State.Done, State.Done, State.Failed, State.Ready, State.Failed };
        window.Sort(1, 3, null);
        if (window[0] != State.Done || window[4] != State.Failed) return 3;
        if (window.BinarySearch(1, 3, (State)2, null) != ~3) return 4;

        Span<WireCode> wire = stackalloc WireCode[] { WireCode.High, WireCode.Low, WireCode.Middle };
        wire.Sort();
        ReadOnlySpan<WireCode> read = wire;
        return wire[0] == WireCode.Low && read.BinarySearch(WireCode.High) == 2 ? 0 : 5;
    }
}
