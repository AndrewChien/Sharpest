using System.Collections.Generic;
using Sharpest.Collections;
namespace Sharpest.Iteration;

public class Leaf { public int Value; }
public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
public static class Kernels
{
    static Leaf Make(int n) => new() { Value=n&65535 };
    static List<Leaf> Build(int count,int seed)
    {
        List<Leaf> values=new(count);
        for(int i=0;i<count;i++) values.Add(Make(seed+i*17));
        return values;
    }
    static int Consume(OwnedIterator<Leaf> it,int stop)
    {
        int index=0;
        int sum=0;
        foreach(var item in it)
        {
            if(index==stop) break;
            sum=(sum+(index+1)*item.Value)&65535;
            index++;
        }
        return (sum+index)&65535;
    }
    static int Take(Leaf value) => value.Value;
    public static int Nodes(int count,int seed)
    {
        if(count<0) count=0;
        return Consume(Build(count,seed).IntoIter(),seed&15);
    }
    public static int Arrays(int count,int seed)
    {
        if(count<0) count=0;
        Leaf[] values=Build(count,seed).IntoArray();
        return Consume(values.IntoIter(),seed&15);
    }
    public static int Entries(int count,int seed)
    {
        if(count<0) count=0;
        List<Entry> values=new(count);
        for(int i=0;i<count;i++)
        {
            int n=(seed+i*17)&65535;
            values.Add(new() { Left=Make(n),Right=Make(n+1),Tag=(n+2)&65535 });
        }
        int index=0;
        int sum=0;
        foreach(var item in values.IntoIter())
        {
            if(index==(seed&15)) break;
            sum=(sum+Take(item.Left)+3*item.Right.Value+item.Tag)&65535;
            index++;
        }
        return (sum+index)&65535;
    }
}
