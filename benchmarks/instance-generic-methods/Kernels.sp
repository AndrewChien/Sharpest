using System.Runtime.CompilerServices;

public struct Selector
{
    public int Flag;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public readonly T Choose<T>(T first,T second) => Flag!=0?first:second;
}

public struct Editor
{
    public int Calls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Swap<T>(ref T first,ref T second)
    {
        T saved=first;first=second;second=saved;Calls++;
    }
}

public struct Slot<T>
{
    public T Value;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public T Replace<U>(T next,U ignored)
    {
        T previous=Value;Value=next;return previous;
    }
}

public struct DirectSlot
{
    public char[] Value;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public char[] Replace(char[] next,int ignored)
    {
        char[] previous=Value;Value=next;return previous;
    }
}

public class Leaf { public int Value; }

public static class Api
{
    public static int Choose(int a,int b,int flag)
    {
        Selector selector=new(){Flag=flag};return selector.Choose(a,b);
    }
    public static int Pack(int a,int b,int flag)
    {
        Selector selector=new(){Flag=flag};
        return (selector.Choose((byte)a,(byte)b)<<16)^selector.Choose((char)a,(char)b);
    }
    public static int Swapped(int a,int b,int ignored)
    {
        Editor editor=new();editor.Swap(ref a,ref b);return (a<<16)^b^editor.Calls;
    }
    public static int Owned(int a,int b,int flag)
    {
        Selector selector=new(){Flag=flag};
        Leaf first=new(){Value=a},second=new(){Value=b};
        Leaf selected=selector.Choose(first,second);return selected.Value;
    }
    public static int Buffer(int length,int seed)
    {
        Slot<char[]> slot=new(){Value=new char[length]};
        for(int i=0;i<length;i++)slot.Value[i]=(char)(seed+i*31);
        char[] previous=slot.Replace(new char[length],true);
        for(int i=0;i<length;i++)slot.Value[i]=(char)(seed+i*17);
        int result=length;
        for(int i=0;i<length;i++)result=(result*31)^previous[i]^slot.Value[i];
        return result;
    }
    public static int Direct(int length,int seed)
    {
        DirectSlot slot=new(){Value=new char[length]};
        for(int i=0;i<length;i++)slot.Value[i]=(char)(seed+i*31);
        char[] previous=slot.Replace(new char[length],1);
        for(int i=0;i<length;i++)slot.Value[i]=(char)(seed+i*17);
        int result=length;
        for(int i=0;i<length;i++)result=(result*31)^previous[i]^slot.Value[i];
        return result;
    }
}
