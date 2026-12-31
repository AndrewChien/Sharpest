using System;

delegate int Transform(int value);
delegate void Update(ref int value);

static class Program
{
    static int PlusThree(int value) => value + 3;
    static int Apply(Transform transform, int value) => transform(value);

    static int Main()
    {
        Transform method = PlusThree;
        Transform lambda = static value => value * 2;
        Transform[] callbacks = { method, lambda };
        if (Apply(callbacks[0], 4) != 7 || callbacks[1].Invoke(4) != 8) return 1;

        int counter = 6;
        Update update = (ref int value) => value++;
        update(ref counter);
        if (counter != 7) return 2;

        Func<int, int> identity = static value => value;
        Transform? optional = method;
        if (!optional.HasValue || optional.Value(identity(4)) != 7) return 3;
        return 0;
    }
}
