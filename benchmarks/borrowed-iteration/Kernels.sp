using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace Sharpest.BorrowedIteration;

public struct Point { public int X; public int Y; }
public class Leaf { public int Value; }
public static class Kernels
{
    public static int Integers(int count,int seed)
    {
        if(count<0) return -1;
        int[] values=new int[count];
        int index=0;
        foreach(ref var item in values.AsSpan()) { item=(seed+index*17)&65535; index++; }
        int sum=0;
        foreach(var item in values) sum=(sum+item)&65535;
        return sum;
    }
    public static int Mutate(int count,int seed)
    {
        if(count<0) return -1;
        List<Point> values=new(count+3);
        for(int i=0;i<count;i++) values.Add(new() { X=(seed+i*17)&65535,Y=(seed-i*3)&65535 });
        var window=CollectionsMarshal.AsSpan(values).Slice(count/4);
        foreach(ref var item in window) item.X=(3*item.X+item.Y)&65535;
        int sum=0;
        foreach(ref readonly var item in window) sum=(sum+(item.X^item.Y))&65535;
        return sum;
    }
    public static int Nodes(int count,int seed)
    {
        if(count<0) return -1;
        List<Leaf> values=new(count+3);
        for(int i=0;i<count;i++) values.Add(new() { Value=(seed+i*17)&65535 });
        int sum=0;
        int index=0;
        foreach(var item in values)
        {
            if(index==(seed&15)) break;
            sum=(sum+(index+1)*item.Value)&65535;
            index++;
        }
        if(count>0) sum+=values[0].Value;
        return (sum+values.Count)&65535;
    }
}
