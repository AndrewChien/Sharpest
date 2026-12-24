using System;
using System.Collections.Generic;
static class Program
{
    static int Main()
    {
        List<byte> values=new(1);
        values.Add(48);
        values.Add(128);
        values.Add(255);
        byte[] buffer=values.IntoArray();
        Span<byte> view=buffer;
        view[2]++;
        return view[0]==48 && view[1]==128 && view[2]==0 ? 0 : 1;
    }
}
