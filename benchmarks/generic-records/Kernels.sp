using System.Runtime.CompilerServices;

public readonly record struct Packet<T>(int Kind,T Value);
public readonly record struct Pair<T>(T First,T Second) where T:unmanaged {
    public Pair<T> Swap()=>new(Second,First);
}
public readonly record struct Direct(char[] Value);
public class Leaf { public int Value; }
public struct Empty { }

public static class Api
{
    public static int Choose(int a,int b,int flag)
    {
        Packet<int> first=new(flag,a),second=new(flag,b);
        Packet<int> selected=flag!=0?first:second;return selected.Value;
    }
    public static int Swapped(int a,int b,int ignored)
    {
        Pair<int> pair=new(a,b);Pair<int> swapped=pair.Swap();
        return (swapped.First<<16)^swapped.Second^1;
    }
    public static int Pack(int a,int b,int flag)
    {
        Packet<byte> first=new(flag,(byte)a),second=new(flag,(byte)b);
        Packet<char> wideFirst=new(flag,(char)a),wideSecond=new(flag,(char)b);
        Packet<byte> small=flag!=0?first:second;Packet<char> wide=flag!=0?wideFirst:wideSecond;
        return (small.Value<<16)^wide.Value;
    }
    public static int Equal(int a,int b,int ignored)
    {
        Pair<int> first=new(a,b),second=new(b,a);return first==second?1:0;
    }
    public static int Hash(int a,int b,int ignored)
    {
        Pair<int> pair=new(a,b);return pair.GetHashCode();
    }
    public static int Owned(int a,int b,int flag)
    {
        Packet<Leaf> first=new(7,new Leaf{Value=a}),second=new(7,new Leaf{Value=b});
        Packet<Leaf> selected=Select(first,second,flag);return selected.Value.Value;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static Packet<T> Select<T>(Packet<T> first,Packet<T> second,int flag)=>flag!=0?first:second;
    static char[] Fill(int length,int seed,int step)
    {
        char[] result=new char[length];for(int i=0;i<length;i++)result[i]=(char)(seed+i*step);return result;
    }
    public static int Buffer(int length,int seed)
    {
        Packet<char[]> first=new(7,Fill(length,seed,31)),second=new(7,Fill(length,seed,17));
        int result=length;
        for(int i=0;i<length;i++)result=(result*31)^first.Value[i]^second.Value[i];
        return result;
    }
    public static int Direct(int length,int seed)
    {
        Direct first=new(Fill(length,seed,31)),second=new(Fill(length,seed,17));
        int result=length;
        for(int i=0;i<length;i++)result=(result*31)^first.Value[i]^second.Value[i];
        return result;
    }
}
