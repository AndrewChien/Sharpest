using System;

namespace Sharpest.CompilerRuntime.Text
{
    internal static class SpanSplit
    {
        internal static int Element(ReadOnlySpan<char> source, Span<Range> destination, char separator, int options) =>
            Core(source, destination, ReadOnlySpan<char>.Empty, separator, 0, options);

        internal static int Sequence(ReadOnlySpan<char> source, Span<Range> destination, ReadOnlySpan<char> separator, int options) =>
            Core(source, destination, separator, '\0', 1, options);

        internal static int Any(ReadOnlySpan<char> source, Span<Range> destination, ReadOnlySpan<char> separators, int options) =>
            Core(source, destination, separators, '\0', 2, options);

        // Only this embedded declaration receives the compiler's options guard.
        private static int CheckOptions(int options) => default;

        private static int Core(ReadOnlySpan<char> source, Span<Range> destination, ReadOnlySpan<char> separators,
            char separator, int kind, int options)
        {
            options = CheckOptions(options);
            if (destination.Length == 0) return 0;
            bool trim = (options & 2) != 0;
            bool remove = (options & 1) != 0;
            if (destination.Length == 1)
            {
                Range whole = Token(source, 0, source.Length, trim);
                if (remove && whole.Start.Value == whole.End.Value) return 0;
                destination[0] = whole;
                return 1;
            }
            int written = 0;
            int start = 0;
            while (true)
            {
                int hit = Find(source, start, separators, separator, kind);
                int end = hit < 0 ? source.Length : hit;
                Range token = Token(source, start, end, trim);
                if (!remove || token.Start.Value != token.End.Value)
                {
                    if (written == destination.Length - 1)
                    {
                        destination[written] = Token(source, start, source.Length, trim);
                        return written + 1;
                    }
                    destination[written] = token;
                    written++;
                }
                if (hit < 0) return written;
                start = end + (kind == 1 ? separators.Length : 1);
            }
        }

        private static Range Token(ReadOnlySpan<char> source, int start, int end, bool trim)
        {
            if (trim)
            {
                while (start < end && WhiteSpace(source[start])) start++;
                while (end > start && WhiteSpace(source[end - 1])) end--;
            }
            return new Range(start, end);
        }

        private static int Find(ReadOnlySpan<char> source, int start, ReadOnlySpan<char> separators, char separator, int kind)
        {
            if (kind == 2 && separators.Length == 0)
            {
                for (int i = start; i < source.Length; i++)
                    if (WhiteSpace(source[i])) return i;
                return -1;
            }
            if (kind == 1 && separators.Length == 0) return -1;
            var tail = source[start..];
            int relative = kind == 0 ? tail.IndexOf(separator) : kind == 1 ? tail.IndexOf(separators) : tail.IndexOfAny(separators);
            return relative < 0 ? -1 : start + relative;
        }

        private static bool WhiteSpace(char value) => value == ' ' || value >= '\u0009' && value <= '\u000D' ||
            value == '\u0085' || value == '\u00A0' || value == '\u1680' || value >= '\u2000' && value <= '\u200A' ||
            value >= '\u2028' && value <= '\u2029' || value == '\u202F' || value == '\u205F' || value == '\u3000';
    }
}
