using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

static class Program
{
    static int Main()
    {
        int[] values={11,3,5,7,13};
        values.AsSpan(1,3).Reverse();
        if(values[0]!=11||values[1]!=7||values[2]!=5||values[3]!=3||values[4]!=13)return 1;

        bool?[] flags={true,null,false};
        flags.AsSpan().Reverse();
        if(!flags[0].HasValue||flags[0].Value||flags[1].HasValue||!flags[2].Value)return 2;

        Span<int> stack=stackalloc int[]{3,5,7,9};
        stack.Reverse();
        if(stack[0]!=9||stack[1]!=7||stack[2]!=5||stack[3]!=3)return 3;

        List<int> list=new(7);
        list.Add(3);list.Add(5);list.Add(7);
        CollectionsMarshal.AsSpan(list).Reverse();
        list.Add(11);
        if(list.Count!=4||list.Capacity!=7||list[0]!=7||list[1]!=5||list[2]!=3||list[3]!=11)return 4;

        Span<int>.Empty.Reverse();
        return 0;
    }
}
