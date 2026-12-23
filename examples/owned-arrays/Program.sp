using System;
public class Leaf { public int Value; }
public struct Entry { public Leaf Left; public Leaf Right; }
public static class Program
{
    static Leaf Replace(ref Leaf target,int value)
    {
        Leaf previous=target;
        target=new() { Value=value };
        return previous;
    }
    static int Sum(ReadOnlySpan<Entry> entries)
    {
        int sum=0;
        for(int i=0;i<entries.Length;i++) sum+=entries[i].Left.Value+entries[i].Right.Value;
        return sum;
    }
    public static int Main()
    {
        Entry[] entries={ new() { Left=new() { Value=1 },Right=new() { Value=2 } },
                          new() { Left=new() { Value=3 },Right=new() { Value=4 } } };
        Leaf old=Replace(ref entries[1].Left,7);
        return Sum(entries)+old.Value-17;
    }
}
