using System;

public struct Slot<T>
{
    public T Value;
    public Slot(T value) { Value=value; }
    public T Replace(T next)
    {
        T previous=Value;
        Value=next;
        return previous;
    }
}

public class Item { public int Value; }

public static class Program
{
    static Slot<T> Wrap<T>(T value) => new(value);
    static T Unwrap<T>(Slot<T> slot) => slot.Value;
    static int Main()
    {
        Slot<Item> slot=Wrap(new Item{Value=3});
        Item previous=slot.Replace(new Item{Value=7});
        Slot<int> scalar=Wrap(7);
        return previous.Value==3 && slot.Value.Value==7 && Unwrap(scalar)==7 ? 0 : 1;
    }
}
