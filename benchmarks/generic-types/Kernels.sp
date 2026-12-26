using System.Runtime.CompilerServices;

public struct Pair<A,B>
{
    public A First;
    public B Second;
    public Pair(A first,B second) { First=first;Second=second; }
}

public struct Slot<T>
{
    public T Value;
    public Slot(T value) { Value=value; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public T Replace(T next)
    {
        T previous=Value;Value=next;return previous;
    }
}

public static class Api
{
    static Pair<A,B> Make<A,B>(A first,B second) => new(first,second);
    public static int Select(int first,int second,int selector)
    {
        Pair<int,int> pair=Make(first,second);
        return selector!=0?pair.First:pair.Second;
    }
    public static int Pack(int first,int second)
    {
        Pair<byte,char> pair=Make((byte)first,(char)second);
        return (pair.First<<16)^pair.Second;
    }
    public static int Replace(int first,int second)
    {
        Slot<int> slot=new(first);
        int previous=slot.Replace(second);
        return unchecked((previous<<16)^slot.Value);
    }
}
