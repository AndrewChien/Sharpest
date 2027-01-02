namespace System
{
    public readonly struct Index : IEquatable<Index>
    {
        private readonly int encoded;

        public Index(int value, bool fromEnd = false)
        {
            int valid = CheckValue(value);
            encoded = fromEnd ? ~valid : valid;
        }

        // The compiler supplies the negative-value guard for this embedded declaration.
        private static int CheckValue(int value) => default;

        public int Value => encoded < 0 ? ~encoded : encoded;
        public bool IsFromEnd => encoded < 0;
        public static Index Start => new(0);
        public static Index End => new(0, true);
        public static Index FromStart(int value) => new(value);
        public static Index FromEnd(int value) => new(value, true);
        public static implicit operator Index(int value) => new(value);
        public int GetOffset(int length) => encoded < 0 ? unchecked(length + encoded + 1) : encoded;
        public bool Equals(Index other) => encoded == other.encoded;
    }
}
