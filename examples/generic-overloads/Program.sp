using System;

class Leaf
{
    public int Value;
}

struct Mapper
{
    public int Select(bool input) => 0;
    public T Select<T>(T input) => input;
}

static class Program
{
    static int Rank<T>(T input) => 3;
    static int Rank(int input) => 7;
    static int Forward<U>(U input) => Rank(input);

    static void Transfer<T>(T input, out T output) { output = input; }
    static void Transfer(bool input) { }

    static int Main()
    {
        Mapper mapper = new();
        Func<int, int> rank = Rank;
        Func<int, int> genericRank = Rank<int>;
        Leaf input = new() { Value = 7 };
        Transfer(input, out var output);
        return Rank(1) == 7 && Rank<int>(1) == 3 && Forward(1) == 3 &&
            rank(1) == 7 && genericRank(1) == 3 && mapper.Select(7) == 7 && output.Value == 7 ? 0 : 1;
    }
}
