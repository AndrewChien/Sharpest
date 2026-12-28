using System.Collections.Generic;

class Leaf { public int Value; }
static class Program {
    static int Main(){
        List<Leaf> values=new(4);
        for(int i=0;i<4;i++)values.Add(new(){Value=i+1});
        values.RemoveAt(index:1);
        values.RemoveAt(values.Count-1);
        values.Add(new(){Value=7});
        return values.Count==3&&values.Capacity==4&&values[0].Value==1&&
            values[1].Value==3&&values[2].Value==7?0:1;
    }
}
