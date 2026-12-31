using Tools;

struct Counter
{
    public int Value;
}

class Leaf
{
    public int Value;
}

namespace Tools
{
    static class Extensions
    {
        public static int Add(this ref Counter value, int amount) { value.Value += amount; return value.Value; }
        public static int Add(this in Counter value, bool enabled) => enabled ? value.Value : 0;
        public static int Rank<T>(this T value) => 3;
        public static int Rank(this int value) => 7;
        public static T Transfer<T>(this T value, int tag) => value;
        public static int Transfer(this Leaf value, bool tag) => 0;
    }
}

static class Program
{
    static int Forward<U>(U value) => value.Rank();

    static int Main()
    {
        Counter counter = new() { Value = 3 };
        int added = counter.Add(4);
        Leaf input = new() { Value = 7 };
        Leaf output = input.Transfer(0);
        return added == 7 && counter.Add(true) == 7 && 1.Rank() == 7 &&
            1.Rank<int>() == 3 && Forward(1) == 3 && output.Value == 7 ? 0 : 1;
    }
}
