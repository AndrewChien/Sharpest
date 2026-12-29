using System.Collections.Generic;

class Leaf { public int Value; }
static class Program
{
    static int Main()
    {
        List<Leaf> values=new(8);
        for(int i=0;i<8;i++)values.Add(new(){Value=i+1});
        values.RemoveRange(count:5,index:1);
        if(values.Count!=3||values.Capacity!=8)return 1;
        if(values[0].Value!=1||values[1].Value!=7||values[2].Value!=8)return 2;
        values.RemoveRange(values.Count,0);
        values.RemoveRange(0,values.Count);
        values.Add(new(){Value=11});
        return values.Count==1&&values.Capacity==8&&values[0].Value==11?0:3;
    }
}
