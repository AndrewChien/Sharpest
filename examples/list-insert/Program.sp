using System.Collections.Generic;

class Leaf { public int Value; }
static class Program
{
    static int Main()
    {
        List<Leaf> values=new(2);
        values.Add(new(){Value=1});
        values.Add(new(){Value=3});
        values.Insert(item:new(){Value=2},index:1);
        if(values.Count!=3||values.Capacity!=4)return 1;
        if(values[0].Value!=1||values[1].Value!=2||values[2].Value!=3)return 2;
        values.Insert(0,new(){Value=7});
        values.Insert(values.Count,new(){Value=11});
        if(values.Capacity!=8||values[0].Value!=7||values[4].Value!=11)return 3;
        values.RemoveRange(1,3);
        return values.Count==2&&values[0].Value==7&&values[1].Value==11?0:4;
    }
}
