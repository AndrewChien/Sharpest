// Derived from TinyCsvParser, MIT; copyright Philipp Wagner and Contributors.
// Pinned original source and license: ../../third_party/tinycsvparser/.
// This is an adapted leaf probe, not the complete parser or package.
using System;

struct CsvFieldRange
{
    public int Start;
    public int Length;
    public bool IsQuoted;
    public bool NeedsUnescape;
}
struct CsvOptions
{
    public char Delimiter;
    public char QuoteChar;
    public char EscapeChar;
}
static class CsvTokenizer
{
    private enum ParseState { Normal, InQuotedField, AfterQuote }
    public static int SplitLine(ReadOnlySpan<char> line, Span<CsvFieldRange> ranges, in CsvOptions options, out bool overflow, out int errorCode, out int errorPosition)
    {
        int rangeCount = 0, fieldStart = 0;
        ParseState state = ParseState.Normal;
        bool needsUnescape = false;
        overflow = false;
        errorCode = 0;
        errorPosition = 0;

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
                            errorCode = 1;
                            errorPosition = i + 1;
                            return rangeCount;
                        }

                        state = ParseState.InQuotedField;
                    }
                    else if (c == options.Delimiter)
                    {
                        ranges[rangeCount++] = new CsvFieldRange { Start=fieldStart, Length=i-fieldStart, IsQuoted=false, NeedsUnescape=false };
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
                        ranges[rangeCount++] = new CsvFieldRange { Start=fieldStart, Length=i-fieldStart, IsQuoted=true, NeedsUnescape=needsUnescape };
                        fieldStart = i + 1;
                        state = ParseState.Normal;
                        needsUnescape = false;
                    }
                    else
                    {
                        errorCode = 2;
                        errorPosition = i + 1;
                        return rangeCount;
                    }
                    break;
            }
        }
        if (rangeCount < ranges.Length)
        {
            ranges[rangeCount++] = new CsvFieldRange { Start=fieldStart, Length=line.Length-fieldStart, IsQuoted=state!=ParseState.Normal, NeedsUnescape=needsUnescape };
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
