using System.Collections.Generic;
class Leaf { public int Value; }
static class Program
{
    static Leaf First()
    {
        List<Leaf> values=new(8);
        for(int i=1;i<=3;i++) values.Add(new() { Value=i });
        foreach(var item in values.IntoIter()) return item;
        return new() { Value=0 };
    }
    static int Main()
    {
        Leaf first=First();
        return first.Value==1 ? 0 : 1;
    }
}
