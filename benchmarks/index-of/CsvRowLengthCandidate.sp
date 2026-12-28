// Derived from TinyCsvParser CsvRow, MIT; Philipp Wagner and Contributors.
// Text ownership is explicit: scratch-backed views or an owned Utf16String.
using System;
using Sharpest.Text;
using TinyCsvParser.Models;

namespace TinyCsvParser.Native;

public readonly ref struct CsvRow
{
    private readonly ReadOnlySpan<char> _line;
    private readonly ReadOnlySpan<CsvFieldRange> _ranges;
    private readonly CsvOptions _options;

    public int RecordIndex { get; }
    public int LineNumber { get; }

    public CsvRow(ReadOnlySpan<char> line, ReadOnlySpan<CsvFieldRange> ranges,
        CsvOptions options, int recordIndex, int lineNumber)
    {
        _line = line;
        _ranges = ranges;
        _options = options;
        RecordIndex = recordIndex;
        LineNumber = lineNumber;
    }

    public int Count => _ranges.Length;

    // Length follows GetSpan, including the original NeedsUnescape precedence.
    public int GetSpanLength(int index)
    {
        if (index >= _ranges.Length) return 0;
        CsvFieldRange range = _ranges[index];
        ReadOnlySpan<char> raw = _line.Slice(range.Start, range.Length);
        if (range.NeedsUnescape) return UnescapedLength(raw[1..^1]);
        return range.IsQuoted && raw.Length >= 2 ? raw.Length - 2 : raw.Length;
    }

    // Only the escaped path writes scratch; check its capacity before writing.
    public ReadOnlySpan<char> GetSpan(int index, Span<char> scratch)
    {
        if (index >= _ranges.Length) return ReadOnlySpan<char>.Empty;
        CsvFieldRange range = _ranges[index];
        ReadOnlySpan<char> raw = _line.Slice(range.Start, range.Length);
        if (range.NeedsUnescape)
        {
            ReadOnlySpan<char> content = raw[1..^1];
            var destination = scratch[..UnescapedLength(content)];
            UnescapeInto(content, destination);
            return destination;
        }
        if (range.IsQuoted && raw.Length >= 2) return raw[1..^1];
        return raw;
    }

    // Preserve GetString's different flag precedence; return independent storage.
    public Utf16String GetString(int index)
    {
        if (index >= _ranges.Length) return Utf16String.Empty;
        CsvFieldRange range = _ranges[index];
        ReadOnlySpan<char> raw = _line.Slice(range.Start, range.Length);
        if (!range.IsQuoted) return Utf16String.FromChars(raw);
        if (!range.NeedsUnescape)
            return raw.Length < 2 ? Utf16String.Empty : Utf16String.FromChars(raw[1..^1]);
        ReadOnlySpan<char> content = raw[1..^1];
        char[] data = new char[UnescapedLength(content)];
        UnescapeInto(content, data);
        return Utf16String.FromArray(data);
    }

    private int UnescapedLength(ReadOnlySpan<char> content)
    {
        int length = 0, i = 0;
        // Sparse escapes: skip long literal runs; dense/short tails keep the scalar loop.
        while (content.Length - i >= 32)
        {
            int found = content[i..].IndexOf(_options.EscapeChar);
            if (found < 0) return length + content.Length - i;
            if (found < 16) break;
            length += found;
            i += found;
            if (i + 1 < content.Length &&
                (content[i + 1] == _options.QuoteChar || content[i + 1] == _options.EscapeChar)) i++;
            length++;
            i++;
        }
        for (; i < content.Length; i++)
        {
            if (content[i] == _options.EscapeChar && i + 1 < content.Length &&
                (content[i + 1] == _options.QuoteChar || content[i + 1] == _options.EscapeChar)) i++;
            length++;
        }
        return length;
    }

    private void UnescapeInto(ReadOnlySpan<char> content, Span<char> destination)
    {
        int destIdx = 0, srcIdx = 0;
        while (srcIdx < content.Length)
        {
            char c = content[srcIdx];
            if (c == _options.EscapeChar && srcIdx + 1 < content.Length &&
                (content[srcIdx + 1] == _options.QuoteChar || content[srcIdx + 1] == _options.EscapeChar))
            {
                destination[destIdx++] = content[srcIdx + 1];
                srcIdx += 2;
                continue;
            }
            destination[destIdx++] = c;
            srcIdx++;
        }
    }
}
