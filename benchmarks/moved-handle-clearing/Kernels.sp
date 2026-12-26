using System.Runtime.CompilerServices;
using System.Collections.Generic;

public struct Slot<T>
{
    public T Value;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public T Replace(T next){T old=Value;Value=next;return old;}
}

public static class Api
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Step(int state,int a,int b)=>(state*31)^a^b;
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int ArrayFinish(in int[] a,in int[] b,int state)
    {
        for(int i=0;i<a.Length;i++)state=(state*17)^a[i];
        for(int i=0;i<b.Length;i++)state=(state*17)^b[i];
        return state;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int ListFinish(in List<int> a,in List<int> b,int state)
    {
        for(int i=0;i<a.Count;i++)state=(state*17)^a[i];
        for(int i=0;i<b.Count;i++)state=(state*17)^b[i];
        return state;
    }
    static int[] First(int seed){int[] a=new int[1];a[0]=seed;return a;}
    static int[] Second(int seed){int[] a=new int[3];a[0]=seed*17+3;a[1]=7;a[2]=11;return a;}
    static List<int> FirstList(int seed){List<int> a=new(1);a.Add(seed);return a;}
    static List<int> SecondList(int seed){List<int> a=new(3);a.Add(seed*17+3);a.Add(7);a.Add(11);return a;}
    public static int ArraySwap(int rounds,int seed)
    {
        Slot<int[]> slot=new(){Value=First(seed)};int[] other=Second(seed);int state=seed;
        for(int i=0;i<rounds;i++){int[] old=slot.Replace(other);other=old;state=(state*31)^slot.Value.Length^other.Length;}
        return ArrayFinish(in slot.Value,in other,state);
    }
    public static int ListSwap(int rounds,int seed)
    {
        Slot<List<int>> slot=new(){Value=FirstList(seed)};List<int> other=SecondList(seed);int state=seed;
        for(int i=0;i<rounds;i++){List<int> old=slot.Replace(other);other=old;state=(state*31)^slot.Value.Count^other.Count;}
        return ListFinish(in slot.Value,in other,state);
    }
    public static int ArrayControl(int rounds,int seed)
    {
        int[] a=First(seed),b=Second(seed);int state=seed;
        for(int i=0;i<rounds;i++)state=Step(state,a.Length,b.Length);
        return (rounds>0&&(rounds&1)!=0)?ArrayFinish(in b,in a,state):ArrayFinish(in a,in b,state);
    }
    public static int ListControl(int rounds,int seed)
    {
        List<int> a=FirstList(seed),b=SecondList(seed);int state=seed;
        for(int i=0;i<rounds;i++)state=Step(state,a.Count,b.Count);
        return (rounds>0&&(rounds&1)!=0)?ListFinish(in b,in a,state):ListFinish(in a,in b,state);
    }
}
