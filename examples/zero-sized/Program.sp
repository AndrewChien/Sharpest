using System;
using System.Collections.Generic;

readonly record struct Unit;
struct Marker { public Unit First; public Unit Second; }
struct Value { public Marker Tag; public int Number; }

static class Program
{
    static int Main()
    {
        List<Marker> markers=new(3);
        for(int i=0;i<7;i++) markers.Add(new());
        if(markers.Count!=7 || markers.Capacity!=12) return 1;

        Marker[] array=markers.IntoArray();
        int visited=0;
        foreach(ref var marker in array.AsSpan()) { marker=new(); visited++; }
        if(visited!=7) return 2;

        var result=Result<Marker,Unit>.Ok(new());
        var optional=Option<Marker>.Some(result.Unwrap());
        Value value=new(){Tag=optional.Unwrap(),Number=7};
        return value.Number==array.Length?0:3;
    }
}
