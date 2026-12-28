using System.Collections.Generic;

class Leaf{public int Value;}
static class Program{
    static void AppendBatch(ref List<Leaf> values,int count){
        values.EnsureCapacity(capacity:values.Count+count);
        for(int i=0;i<count;i++)values.Add(new(){Value=i+1});
    }
    static int Main(){
        List<Leaf> values=new(1);values.Add(new(){Value=7});
        AppendBatch(ref values,16);
        int sum=0;for(int i=0;i<values.Count;i++)sum+=values[i].Value;
        return values.Count==17&&values.Capacity==17&&sum==143?0:1;
    }
}
