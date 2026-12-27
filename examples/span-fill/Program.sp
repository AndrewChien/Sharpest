using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

static class Program
{
    static int Main()
    {
        int[] values={3,5,7,9};
        values.AsSpan(1,2).Fill(value:11);
        if(values[0]!=3||values[1]!=11||values[2]!=11||values[3]!=9)return 1;
        values.AsSpan(1,2).Clear();
        if(values[0]!=3||values[1]!=0||values[2]!=0||values[3]!=9)return 2;

        bool?[] flags={true,false};
        flags.AsSpan().Clear();
        if(flags[0].HasValue||flags[1].HasValue)return 3;

        List<int> list=new(7);
        list.Add(3);list.Add(5);
        CollectionsMarshal.AsSpan(list).Fill(9);
        list.Add(11);
        if(list.Count!=3||list.Capacity!=7||list[0]!=9||list[1]!=9||list[2]!=11)return 4;

        Span<int>.Empty.Fill(7);
        Span<int>.Empty.Clear();
        return 0;
    }
}
