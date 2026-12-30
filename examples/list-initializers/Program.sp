using System.Collections.Generic;

class Leaf
{
    public int Value;
}

static class Program
{
    static int Next(ref int value) => ++value;

    static int Main()
    {
        int calls = 0;
        List<int> numbers = new(2) { Next(ref calls), Next(ref calls), Next(ref calls) };
        List<Leaf> owners = new() { new() { Value = 7 }, new() { Value = 11 } };
        List<Leaf> moved = owners;

        return calls == 3 && numbers.Count == 3 && numbers.Capacity == 4 &&
            numbers[0] == 1 && numbers[1] == 2 && numbers[2] == 3 &&
            moved[0].Value + moved[1].Value == 18 ? 0 : 1;
    }
}
