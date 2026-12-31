using System;
using Counters;

namespace Counters
{
    struct Counter
    {
        public int Value;
    }

    static class CounterExtensions
    {
        public static int Increase(this ref Counter value, int amount = 1)
        {
            value.Value += amount;
            return value.Value;
        }

        public static ref readonly int Observe(this in Counter value) => ref value.Value;

        public static T Identity<T>(this T value) => value;

        public static ReadOnlySpan<T> Tail<T>(this ReadOnlySpan<T> values, int start = 0) => values.Slice(start);
    }
}

class Leaf
{
    public int Value;
}

static class Program
{
    static int Main()
    {
        Counter counter = new() { Value = 3 };
        counter.Increase(amount: 4);
        ref readonly int observed = ref counter.Observe();
        if (observed != 7) return 1;

        int[] values = { 3, 7 };
        ReadOnlySpan<int> view = values;
        if (view.Tail(start: 1)[0] != 7) return 2;

        Leaf first = new() { Value = 7 };
        Leaf moved = first.Identity();
        return moved.Value == 7 ? 0 : 3;
    }
}
