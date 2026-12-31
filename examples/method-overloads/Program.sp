using System;

struct Counter
{
    public int Value;
    public int Add(int amount) { Value += amount; return Value; }
    public int Add(bool enabled) { return enabled ? Value : 0; }
}

struct Ranked<T>
{
    public static int Select(T input) => 3;
    public static int Select(int input) => 7;
    public static int Forward(T input) => Select(input);
}

class Leaf
{
    public int Value;
}

static class Program
{
    static int Read((Leaf item, int tag) input) => input.item.Value;
    static int Read((int item, bool tag) input) => 0;
    static int Map(int value) => value + 3;
    static int Map(bool value) => 0;

    static int Main()
    {
        Counter counter = new() { Value = 3 };
        int value = counter.Add(4);
        Func<int, int> map = Map;
        int owned = Read((new() { Value = 7 }, 1));
        return value == 7 && counter.Add(true) == 7 && map(4) == 7 && owned == 7 &&
            Ranked<int>.Select(1) == 7 && Ranked<int>.Forward(1) == 3 ? 0 : 1;
    }
}
