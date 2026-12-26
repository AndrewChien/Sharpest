using System;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

namespace Sharpest.CsvRowProbe;

public static class Kernels
{
    // Selector ABI transports every code unit using existing readonly exports.
    public static int Probe(ReadOnlySpan<char> line, int flags, int index, int quote, int escape, int path, int selector)
    {
        CsvFieldRange[] ranges = { new(1, line.Length - 2, (flags & 1) != 0, (flags & 2) != 0) };
        TinyCsvParser.Native.CsvRow row = new(line, ranges, new(';', (char)quote, (char)escape), 17, 23);
        if (path == 0)
        {
            char[] scratch = new char[line.Length + 3];
            for (int i = 0; i < scratch.Length; i++) scratch[i] = (char)0xabcd;
            var value = row.GetSpan(index, scratch);
            int result = selector < 0 ? value.Length : value[selector];
            if (value.Length != row.GetSpanLength(index)) return -998;
            for (int i = index == 0 && (flags & 2) != 0 ? value.Length : 0; i < scratch.Length; i++)
                if (scratch[i] != (char)0xabcd) return -999;
            return result;
        }
        var text = row.GetString(index);
        return selector < 0 ? text.Length : text[selector];
    }

    // Three-int ABI also permits actual module heap observation.
    public static int Retained(int length, int mode, int seed)
    {
        if (length < 0) return -1;
        char[] line = new char[length + 4];
        line[0] = '"'; line[length + 3] = '"'; line[length + 1] = '"'; line[length + 2] = '"';
        for (int i = 0; i < length; i++) line[i + 1] = (char)(seed + i * 17);
        CsvFieldRange[] ranges = { new(0, length + 4, true, true) };
        TinyCsvParser.Native.CsvRow row = new(line, ranges, CsvOptions.Rfc4180, 7, 11);
        if ((mode & 1) == 0)
        {
            char[] scratch = new char[row.GetSpanLength(0)];
            var value = row.GetSpan(0, scratch);
            int total = value.Length;
            for (int i = 0; i < value.Length; i++) total += value[i];
            return total;
        }
        var text = row.GetString(0);
        line[1] = 'z'; ranges[0] = new(0, 0, false, false);
        int result = text.Length;
        for (int i = 0; i < text.Length; i++) result += text[i];
        return result;
    }
}
