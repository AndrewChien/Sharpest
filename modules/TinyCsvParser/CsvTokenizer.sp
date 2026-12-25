// Derived from TinyCsvParser, MIT; copyright Philipp Wagner and Contributors.
// Pinned original source and license: ../../third_party/tinycsvparser/.
// This is an adapted leaf probe, not the complete parser or package.
using System;
using TinyCsvParser.Models;
namespace TinyCsvParser.Native;

public struct CsvOptions
{
    public char Delimiter;
    public char QuoteChar;
    public char EscapeChar;
}
public static class CsvTokenizer
{
    private enum ParseState { Normal, InQuotedField, AfterQuote }
    public static int SplitLine(ReadOnlySpan<char> line, Span<CsvFieldRange> ranges, in CsvOptions options, int recordIndex, int lineNumber, out bool overflow, out CsvMappingError? error)
    {
        int rangeCount = 0, fieldStart = 0;
        ParseState state = ParseState.Normal;
        bool needsUnescape = false;
        overflow = false;
        error = null;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (rangeCount >= ranges.Length) { overflow = true; return rangeCount; }

            switch (state)
            {
                case ParseState.Normal:
                    if (c == options.QuoteChar)
                    {
                        if (i != fieldStart)
                        {
                            error = new CsvMappingError(recordIndex, lineNumber, rangeCount, $"Unexpected quote character at position {i + 1}. Quotes must enclose the whole field.");
                            return rangeCount;
                        }

                        state = ParseState.InQuotedField;
                    }
                    else if (c == options.Delimiter)
                    {
                        ranges[rangeCount++] = new CsvFieldRange(fieldStart, i - fieldStart, false, false);
                        fieldStart = i + 1;
                    }
                    break;
                case ParseState.InQuotedField:
                    if (IsEscapeSequence(line, i, in options))
                    {
                        i++;
                        needsUnescape |= line[i] == options.QuoteChar;
                    }
                    else if (c == options.QuoteChar)
                    {
                        state = ParseState.AfterQuote;
                    }

                    break;
                case ParseState.AfterQuote:
                    if (c == options.Delimiter)
                    {
                        ranges[rangeCount++] = new CsvFieldRange(fieldStart, i - fieldStart, true, needsUnescape);
                        fieldStart = i + 1;
                        state = ParseState.Normal;
                        needsUnescape = false;
                    }
                    else
                    {
                        error = new CsvMappingError(recordIndex, lineNumber, rangeCount, $"Unexpected character '{c}' after closing quote at position {i + 1}.");
                        return rangeCount;
                    }
                    break;
            }
        }
        if (rangeCount < ranges.Length)
        {
            ranges[rangeCount++] = new CsvFieldRange(fieldStart, line.Length - fieldStart, state != ParseState.Normal, needsUnescape);
        }
        else
        {
            overflow = true;
        }

        return rangeCount;
    }

    private static bool IsEscapeSequence(ReadOnlySpan<char> line, int i, in CsvOptions options)
    {
        return line[i] == options.EscapeChar && i + 1 < line.Length && (line[i + 1] == options.QuoteChar || line[i + 1] == options.EscapeChar);
    }

}
