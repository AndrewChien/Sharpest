interface ISelect
{
    int Select(int first = 3, int second = 4);
    int Select(bool enabled);
}

struct Selector : ISelect
{
    public int Select(bool other) => 0;
    public int Select(int left = 30, int right = 40) => left + right;
}

interface IIdentity<V>
{
    V Convert(V value);
    int Convert(bool enabled);
}

struct Identity<V> : IIdentity<V> where V : unmanaged
{
    public int Convert(bool other) => 0;
    public V Convert(V other) => other;
}

interface IByte
{
    int Pick(byte value);
}

struct ByteSelector : IByte
{
    public int Pick(int value) => 3;
    public int Pick(byte value) => 7;
}

static class Program
{
    static int Read<T>(ref T value) where T : ISelect => value.Select(second: 4);
    static V Convert<C, V>(ref C value, V input) where C : IIdentity<V> => value.Convert(input);
    static int ReadByte<T>(ref T value) where T : IByte => value.Pick(1);

    static int Main()
    {
        Selector selector = new();
        Identity<int> identity = new();
        ByteSelector bytes = new();
        int selected = Read(ref selector);
        int converted = Convert<Identity<int>, int>(ref identity, 7);
        int selectedByte = ReadByte(ref bytes);
        return selected == 7 && selector.Select() == 70 && converted == 7 &&
            selectedByte == 7 && bytes.Pick(1) == 3 ? 0 : 1;
    }
}
