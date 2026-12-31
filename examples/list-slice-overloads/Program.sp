interface IItems
{
    int Length { get; }
    int this[int index] { get; }
    int[] Slice(int start, int count);
    int Slice(bool start, bool count);
}

struct Items : IItems
{
    public int Length => 4;
    public int this[int index] => index + 1;
    public int Slice(bool first, bool second) => 0;
    public int[] Slice(int first, int second) => new[] { first + second + 4 };
}

struct Box<T> where T : unmanaged
{
    public int Length => 3;
    public int this[int index] => index + 1;
    public int Slice(T start, int count) => 0;
    public int Slice(int start, int count) => 7;
    public int Read() => this is [1, .. var part] ? part : 0;
}

class Leaf
{
    public int Value;
}

class ReferenceItems
{
    public Leaf Child;
    public int Length => 3;
    public int this[int index] => index + 1;
    public int Slice(bool start, bool count) => 0;
    public ref Leaf Slice(int start, int count) => ref Child;
}

static class Program
{
    static int Read<T>(T value) where T : unmanaged, IItems =>
        value is [1, .. var middle, 4] ? middle[0] : 0;

    static int Main()
    {
        Items items = new();
        Box<int> box = new();
        ReferenceItems references = new() { Child = new() { Value = 7 } };
        int selected = Read(items);
        int exact = box.Read();
        bool found = references is [1, .. { Value: 7 }];
        return selected == 7 && exact == 7 && found && references.Child.Value == 7 ? 0 : 1;
    }
}
