using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
class Item { public int Value; }
static class Program
{
    static int Main()
    {
        List<Item> values=new(4);
        values.Add(new() { Value=3 });
        values.Add(new() { Value=7 });
        int before=0;
        foreach(var item in values) before+=item.Value;
        foreach(ref var item in CollectionsMarshal.AsSpan(values)) item.Value++;
        int after=0;
        foreach(ref readonly var item in CollectionsMarshal.AsSpan(values)) after+=item.Value;
        return before==10 && after==12 && values.Count==2 ? 0 : 1;
    }
}
