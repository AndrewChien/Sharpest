readonly struct RecordPosition
{
    private readonly int _offset;
    public int RecordIndex { get; }
    public int LineNumber { get; }

    public RecordPosition(int offset, int recordIndex, int lineNumber)
    {
        _offset = offset;
        RecordIndex = recordIndex;
        LineNumber = lineNumber;
    }

    public int Offset => _offset;
    public int Sum() => _offset + RecordIndex + LineNumber;
}

struct WorkBuffer
{
    public int[] Items { get; }

    public WorkBuffer(int value)
    {
        Items = new int[] { value };
    }

    public readonly int Read() => Items[0];
}

static class Program
{
    static int Read(in RecordPosition position) => position.Sum();

    static int Main()
    {
        RecordPosition position = new(1, 2, 4);
        WorkBuffer buffer = new(Read(in position));
        return position.Offset == 1 && position.RecordIndex == 2 &&
            position.LineNumber == 4 && buffer.Read() == 7 ? 0 : 1;
    }
}
