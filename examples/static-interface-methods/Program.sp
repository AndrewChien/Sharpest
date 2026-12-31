using System;

interface IFactory<T>
{
    static abstract T Create(int value = 7);
    static abstract U Echo<U>(U value);
}

class Item : IFactory<Item>
{
    public int Value;

    public static Item Create(int input = 70) => new() { Value = input };
    public static V Echo<V>(V input) => input;
}

static class Program
{
    static T Make<T>() where T : IFactory<T> => T.Create();
    static Func<int, int> Identity<C>() where C : IFactory<C> => C.Echo;

    static int Main()
    {
        Item item = Make<Item>();
        Func<int, int> identity = Identity<Item>();
        return identity(item.Value) == 7 ? 0 : 1;
    }
}
