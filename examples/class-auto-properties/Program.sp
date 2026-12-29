using System;

class Entry<T> {
    public T Value {get;}
    public int Tag {get;}
    public Entry(T value,int tag=7){Value=value;Tag=tag;}
}

class Samples {
    public int[] Values {get;}
    public int Count {get;}
    public Samples(int n){Values=new int[]{n,n+1};Count=Values.Length;}
}

static class Program {
    static ReadOnlySpan<int> View(in Samples samples)=>samples.Values;
    public static int Main(){
        Entry<int> entry=new(tag:3,value:4);
        Samples samples=new(7);
        var view=View(in samples);
        int first=view[0];
        samples=new(1);
        return entry.Value+entry.Tag==7&&first==7&&samples.Count==2?0:1;
    }
}
