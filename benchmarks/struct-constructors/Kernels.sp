namespace Sharpest.ConstructorProbe
{
    public readonly struct Position
    {
        private readonly int _offset;
        public int RecordIndex { get; }
        public int LineNumber { get; }
        public Position(int offset, int recordIndex, int lineNumber)
        {
            _offset = offset;
            RecordIndex = recordIndex;
            LineNumber = lineNumber;
        }
        public int Sum() => _offset + RecordIndex + LineNumber;
    }

    public readonly struct Stamp
    {
        public int Value { get; }
        public Stamp() { Value = 7; }
    }

    public struct Counter
    {
        public int Value { get; }
        public Counter(int seed, int rounds)
        {
            Value = seed;
            for (int i = 0; i < (rounds & 7); i++) Value = Value * 33 + i;
        }
        public readonly int Read() => Value;
    }

    public readonly struct Buffer
    {
        private readonly int[] _items;
        public Buffer(int length, int seed)
        {
            int[] items = new int[length];
            for (int i = 0; i < items.Length; i++) items[i] = seed + i;
            _items = items;
        }
        public int Sum()
        {
            int total = 0;
            for (int i = 0; i < _items.Length; i++) total += _items[i];
            return total;
        }
    }

    public static class Kernels
    {
        public static int Sum(int offset, int recordIndex, int lineNumber) => new Position(offset, recordIndex, lineNumber).Sum();
        public static int Stamp(int kind)
        {
            Stamp value = default;
            if (kind == 0) value = new Stamp();
            return value.Value;
        }
        public static int Evolve(int seed, int rounds) => new Counter(seed, rounds).Read();
        public static int Owned(int length, int seed)
        {
            if (length < 0) return -1;
            Buffer value = new(length, seed);
            return value.Sum();
        }
    }
}
