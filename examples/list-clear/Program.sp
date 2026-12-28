using System.Collections.Generic;

class Leaf { public int Value; }
static class Program {
    static int Main(){
        List<Leaf> values=new(12);int sum=0;
        for(int batch=0;batch<4;batch++){
            for(int i=0;i<12;i++)values.Add(new(){Value=i});
            foreach(var value in values)sum+=value.Value;
            values.Clear();
        }
        return sum==264&&values.Count==0&&values.Capacity==12?0:1;
    }
}
