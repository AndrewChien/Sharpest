using System.Collections.Generic;
namespace Sharpest.IntoArray;

public class Leaf { public int Value; }
public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
public static class Kernels
{
    static Leaf Make(int n) => new() { Value=n&65535 };
    static int Read(in Leaf[] values,int depth)
    {
        if(depth<=0)
        {
            int sum=0;
            for(int i=0;i<values.Length;i++) sum=(sum+(i+1)*values[i].Value)&65535;
            return sum;
        }
        return (3*Read(in values,depth-1)+5*Read(in values,depth-1)+depth)&65535;
    }
    static int ReadEntries(in Entry[] values,int depth)
    {
        if(depth<=0)
        {
            int sum=0;
            for(int i=0;i<values.Length;i++) sum=(sum+values[i].Left.Value+3*values[i].Right.Value+values[i].Tag)&65535;
            return sum;
        }
        return (3*ReadEntries(in values,depth-1)+5*ReadEntries(in values,depth-1)+depth)&65535;
    }
    static int Finish(List<Leaf> values)
    {
        Leaf[] result=values.IntoArray();
        return (Read(in result,3)+result.Length)&65535;
    }
    public static int Full(int count,int seed)
    {
        if(count<0) count=0;
        List<Leaf> values=new(count);
        for(int i=0;i<count;i++) values.Add(Make(seed+i*17));
        return Finish(values);
    }
    public static int Spare(int count,int seed)
    {
        if(count<0) count=0;
        List<Leaf> values=new(count);
        for(int i=0;i<count;i++)
        {
            if(i==(seed&15)) break;
            values.Add(Make(seed+i*17));
        }
        return Finish(values);
    }
    public static int Entries(int count,int seed)
    {
        if(count<0) count=0;
        List<Entry> values=new(count);
        for(int i=0;i<count;i++)
        {
            if(i==(seed&15)) break;
            int n=(seed+i*17)&65535;
            values.Add(new() { Left=Make(n),Right=Make(n+1),Tag=(n+2)&65535 });
        }
        Entry[] result=values.IntoArray();
        return (ReadEntries(in result,3)+result.Length)&65535;
    }
}
