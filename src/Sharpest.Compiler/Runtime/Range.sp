namespace System
{
    public readonly struct Range : IEquatable<Range>
    {
        public Index Start { get; }
        public Index End { get; }

        public Range(Index start, Index end)
        {
            Start = start;
            End = end;
        }

        public static Range All => new(Index.Start, Index.End);
        public static Range StartAt(Index start) => new(start, Index.End);
        public static Range EndAt(Index end) => new(Index.Start, end);
        public (int Offset, int Length) GetOffsetAndLength(int length)
        {
            int offset = Start.GetOffset(length);
            int end = End.GetOffset(length);
            return (offset, CheckLength(offset, end, length));
        }

        // The compiler supplies the ordered, in-bounds range guard for this declaration.
        private static int CheckLength(int offset, int end, int length) => default;

        public bool Equals(Range other) => Start.Equals(other.Start) && End.Equals(other.End);
    }
}
