using System;

class Counter {
    public int Value {get; private set;}
    public void Add(int amount){Value+=amount;}
}
class Samples {
    public int[] Values {get;set;}
    public Samples(int n){Values=new int[]{n};}
}
struct Entity {public int Id{get;set;}public bool Active{get;set;}}

static class Program {
    public static int Main(){
        Counter counter=new();counter.Add(7);
        Entity entity=new(){Id=counter.Value,Active=true};
        Samples samples=new(7);
        ReadOnlySpan<int> view=samples.Values;
        int first=view[0];
        samples.Values=new int[]{1};
        return entity.Id==7&&entity.Active&&first==7&&samples.Values[0]==1?0:1;
    }
}
