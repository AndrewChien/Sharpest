using System;

public struct Slot<T>
{
    public T Value;
    public T Replace<U>(T next, U ignored)
    {
        T previous=Value;
        Value=next;
        return previous;
    }
    public readonly U Keep<U>(U value) => value;
}

public struct Reader
{
    public readonly T First<T>(ReadOnlySpan<T> values) where T:unmanaged => values[0];
}

public class Item { public int Value; }

public static class Program
{
    static int Main()
    {
        Slot<Item> slot=new(){Value=new(){Value=3}};
        Item previous=slot.Replace(new Item{Value=7},true);
        Reader reader=new();
        int[] values={7};
        int value=reader.First<int>(values);
        return previous.Value==3 && slot.Value.Value==7 && slot.Keep(value)==7 ? 0 : 1;
    }
}
