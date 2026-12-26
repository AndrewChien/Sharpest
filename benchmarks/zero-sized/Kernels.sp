using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

public struct Empty { }
public readonly record struct Unit;
public struct Nested { public Empty First; public Unit Second; }
public struct Mixed { public Empty First; public int Value; public Nested Last; }

public static class ZeroSized
{
    public static int Run(int count, int seed)
    {
        Empty[] array=new Empty[count];
        List<Nested> list=new(count);
        int checksum=seed;
        for(int i=0;i<count;i++) list.Add(Make(ref checksum,i));
        foreach(var value in list.IntoIter()) checksum=checksum*17+1;
        return checksum+array.Length;
    }

    public static int Grow(int count, int seed)
    {
        List<Nested> list=new();
        int checksum=seed;
        for(int i=0;i<count;i++) list.Add(Make(ref checksum,i));
        Nested[] array=list.IntoArray();
        foreach(var value in array) checksum=checksum*17+1;
        return checksum+array.Length;
    }

    public static int Buffer(int count, int seed)
    {
        byte[] array=new byte[count];
        for(int i=0;i<count;i++) array[i]=(byte)(seed+i);
        return Sum(in array,seed);
    }

    private static Nested Make(ref int checksum,int index)
    {
        checksum=checksum*31+index;
        return new();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Sum(in byte[] array,int seed)
    {
        int checksum=seed;
        foreach(var value in array) checksum=checksum*17+value;
        return checksum;
    }
}
