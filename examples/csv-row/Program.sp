using System;
using Sharpest.Text;
using TinyCsvParser.Models;
using TinyCsvParser.Native;

static class Program
{
    static int Main()
    {
        char[] line = { '"', 'a', '"', '"', 'b', '"', ';', 'x' };
        CsvFieldRange[] ranges = { new(0, 6, true, true), new(7, 1, false, false) };
        CsvRow row = new(line, ranges, CsvOptions.Rfc4180, 7, 11);
        if (row.Count != 2 || row.RecordIndex != 7 || row.LineNumber != 11) return 1;
        char[] scratch = new char[row.GetSpanLength(0)];
        var view = row.GetSpan(0, scratch);
        if (view.Length != 3 || view[0] != 'a' || view[1] != '"' || view[2] != 'b') return 2;
        var retained = row.GetString(0);
        if (row.GetSpan(1, Span<char>.Empty)[0] != 'x' || row.GetSpan(99, Span<char>.Empty).Length != 0) return 3;
        line[1] = 'z';
        scratch[0] = 'q';
        if (retained.Length != 3 || retained[0] != 'a' || retained[1] != '"' || retained[2] != 'b') return 4;
        return 0;
    }
}
