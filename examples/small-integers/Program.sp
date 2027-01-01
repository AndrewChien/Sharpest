using System;
using System.Collections.Generic;

readonly record struct Sample(sbyte Delta, short Offset, ushort Count);

static class Program
{
    static int Score(in Sample value) => value.Delta + value.Offset + value.Count;

    static int Main()
    {
        Sample sample = new(-37, -12345, 60001);
        short[] samples = [short.MinValue, 0, short.MaxValue];
        short? low = samples[0];
        low++;
        List<ushort> ids = new() { 0, 60001, 65535 };
        ReadOnlySpan<sbyte> flags = [-128, 0, 127];
        string message = $"{sample.Delta},{low.Value},{sample.Count}";
        return Score(in sample) == 47619 && flags.IndexOf((sbyte)-128) == 0 &&
            ids.Contains(60001) && message == "-37,-32767,60001" ? 0 : 1;
    }
}
