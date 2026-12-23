using System.Collections.Generic;
namespace Sharpest.Lists;

public class Leaf { public int Value; }
public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
public static class Kernels
{
    static Leaf Make(int n) => new() { Value=n&65535 };
    static int Read(in List<Leaf> values,int depth)
    {
        if(depth<=0)
        {
            int sum=0;
            for(int i=0;i<values.Count;i++) sum=(sum+(i+1)*values[i].Value)&65535;
            return sum;
        }
        return (3*Read(in values,depth-1)+5*Read(in values,depth-1)+depth)&65535;
    }
    static int ReadEntries(in List<Entry> values,int depth)
    {
        if(depth<=0)
        {
            int sum=0;
            for(int i=0;i<values.Count;i++) sum=(sum+values[i].Left.Value+3*values[i].Right.Value+values[i].Tag)&65535;
            return sum;
        }
        return (3*ReadEntries(in values,depth-1)+5*ReadEntries(in values,depth-1)+depth)&65535;
    }
    public static int Prefix(int count,int seed)
    {
        if(count<0) count=0;
        List<Leaf> values=new(count);
        for(int i=0;i<count;i++)
        {
            if(i==(seed&15)) return (Read(in values,3)+values.Count)&65535;
            values.Add(Make(seed+i*17));
        }
        return (Read(in values,3)+values.Count)&65535;
    }
    public static int Grow(int count,int seed)
    {
        if(count<0) count=0;
        List<Entry> values=new(1);
        for(int i=0;i<count;i++)
        {
            int n=(seed+i*17)&65535;
            values.Add(new() { Left=Make(n),Right=Make(n+1),Tag=(n+2)&65535 });
        }
        return (ReadEntries(in values,3)+values.Count)&65535;
    }
}
