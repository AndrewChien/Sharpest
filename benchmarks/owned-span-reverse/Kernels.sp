using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public class Leaf {public int Value;}
public struct Entry {public Leaf Value;public int Code;}
public static class Api {
    public static int Leaves(int length,int seed){
        List<Leaf> values=new(length+2);
        for(int i=0;i<length+2;i++)values.Add(new(){Value=seed+i*31});
        CollectionsMarshal.AsSpan(values).Slice(1,length).Reverse();
        return FoldLeaves(CollectionsMarshal.AsSpan(values),length);
    }
    public static int Entries(int length,int seed){
        List<Entry> values=new(length+2);
        for(int i=0;i<length+2;i++)values.Add(new(){Value=new(){Value=seed+i*31},Code=seed+i*17});
        CollectionsMarshal.AsSpan(values).Slice(1,length).Reverse();
        return FoldEntries(CollectionsMarshal.AsSpan(values),length);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int FoldLeaves(ReadOnlySpan<Leaf> values,int result){
        for(int i=0;i<values.Length;i++)result=(result*31)^values[i].Value;
        return result;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int FoldEntries(ReadOnlySpan<Entry> values,int result){
        for(int i=0;i<values.Length;i++){
            result=(result*31)^values[i].Value.Value;
            result=(result*31)^values[i].Code;
        }
        return result;
    }
}
