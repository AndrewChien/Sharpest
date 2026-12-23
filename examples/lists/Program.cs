using System.Collections.Generic;

public class Leaf { public int Value; }
public struct Entry { public Leaf Left; public Leaf Right; public int Tag; }
public static class Program
{
    static Leaf Make(int n) => new() { Value=n };
    static int BuildUntil(int capacity,int stop)
    {
        List<Leaf> values=new(capacity);
        for(int i=0;i<capacity;i++)
        {
            if(i==stop) return values.Count;
            values.Add(Make(i));
        }
        return values.Count;
    }
    static int Sum(in List<Entry> values)
    {
        int sum=0;
        for(int i=0;i<values.Count;i++) sum+=values[i].Left.Value+values[i].Right.Value+values[i].Tag;
        return sum;
    }
    static int Main()
    {
        List<Entry> values=new(1);
        for(int i=0;i<5;i++) values.Add(new() { Left=Make(i),Right=Make(i+1),Tag=i+2 });
        ref Entry first=ref values[0];
        int before=first.Left.Value;
        values.Add(new() { Left=Make(7),Right=Make(8),Tag=9 });
        return before==0 && values.Count==6 && values.Capacity==8 && Sum(in values)==69 && BuildUntil(7,3)==3 ? 0 : 1;
    }
}
