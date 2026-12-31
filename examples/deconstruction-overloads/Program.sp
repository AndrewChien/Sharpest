interface IParts
{
    void Deconstruct(out int left, out int right);
    void Deconstruct(out int left, out int middle, out int right);
}

struct Parts : IParts
{
    public int Value;
    public readonly void Deconstruct(out int a, out int b, out int c) { a = Value; b = 2; c = 2; }
    public readonly void Deconstruct(out int a, out int b) { a = Value; b = 4; }
}

struct Box<T> where T : unmanaged
{
    public T Value;
}

static class Extensions
{
    public static void Deconstruct<T>(this Box<T> value, out T first, out int tag) where T : unmanaged
    { first = value.Value; tag = 7; }

    public static void Deconstruct<T>(this Box<T> value, out T first, out int second, out int tag) where T : unmanaged
    { first = value.Value; second = 0; tag = 7; }
}

static class Program
{
    static int Read<T>(T value) where T : unmanaged, IParts =>
        value is (left: var a, right: var b) ? a + b : 0;

    static int Main()
    {
        Parts parts = new() { Value = 3 };
        var (a, b) = parts;
        (int x, int y, int z) = parts;
        int left = 0, right = 0;
        (left, right) = parts;
        int sum = 0;
        Parts[] values = [parts];
        foreach (var (first, middle, last) in values) sum += first + middle + last;
        Box<Parts> box = new() { Value = parts };
        var ((nestedLeft, nestedRight), tag) = box;
        return a + b == 7 && x + y + z == 7 && left + right == 7 && sum == 7 &&
            Read(parts) == 7 && nestedLeft + nestedRight == 7 && tag == 7 ? 0 : 1;
    }
}
