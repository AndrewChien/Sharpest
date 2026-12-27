using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

class Leaf {public int Value;}
readonly record struct Message(int Code,string Text);
static class Program {
    static void Reverse<T>(Span<T> values)=>values.Reverse();
    static int Main(){
        Leaf[] items={new(){Value=3},new(){Value=5},new(){Value=7}};
        Reverse(items.AsSpan());
        if(items[0].Value!=7||items[1].Value!=5||items[2].Value!=3)return 1;
        items[0]=new(){Value=11};
        if(items[2].Value!=3)return 2;

        Message[] messages={new(3,$"{3}"),new(7,$"{7}")};
        messages.AsSpan().Reverse();
        if(messages[0].Code!=7||messages[0].Text!="7"||messages[1].Text!="3")return 3;

        List<Leaf> values=new(7);
        values.Add(new(){Value=3});values.Add(new(){Value=7});
        CollectionsMarshal.AsSpan(values).Reverse();
        values.Add(new(){Value=11});
        return values.Count==3&&values.Capacity==7&&values[0].Value==7&&values[1].Value==3&&values[2].Value==11?0:4;
    }
}
