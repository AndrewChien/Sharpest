interface ILogic<T> where T : ILogic<T>
{
    static abstract bool operator true(in T value);
    static abstract bool operator false(in T value);
    static abstract T operator &(T left, T right);
    static abstract T operator |(T left, T right);
}

readonly record struct Decision(int Value) : ILogic<Decision>
{
    public static bool operator true(in Decision value) => value.Value > 0;
    public static bool operator false(in Decision value) => value.Value < 0;
    public static Decision operator &(Decision left, Decision right) => right;
    public static Decision operator |(Decision left, Decision right) => right;
}

class Choice : ILogic<Choice>
{
    public int Value;

    public static bool operator true(in Choice value) => value.Value > 0;
    public static bool operator false(in Choice value) => value.Value < 0;
    public static Choice operator &(Choice left, Choice right) => right;
    public static Choice operator |(Choice left, Choice right) => right;
}

static class Program
{
    static T And<T>(T left, T right) where T : ILogic<T> => left && right;

    static Choice Mark(ref int calls)
    {
        calls++;
        return new() { Value = 3 };
    }

    static int Main()
    {
        Decision pending = new(0);
        Decision selected = pending && new Decision(7);
        Decision fallback = new Decision(-1) || new Decision(7);
        Choice owned = And(new Choice() { Value = 1 }, new Choice() { Value = 7 });
        int calls = 0;
        Choice skipped = new Choice() { Value = -1 } && Mark(ref calls);
        return selected && fallback
            ? selected.Value == 7 && fallback.Value == 7 && owned.Value == 7
                && skipped.Value == -1 && calls == 0 ? 0 : 1
            : 1;
    }
}
