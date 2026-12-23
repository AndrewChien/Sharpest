using System.Collections.Generic;
class Leaf { public int Value; }
static class Program
{
    static int Main()
    {
        List<Leaf> values=new(8);
        for(int i=1;i<=3;i++) values.Add(new() { Value=i });
        Leaf[] result=values.IntoArray();
        int sum=0;
        for(int i=0;i<result.Length;i++) sum+=result[i].Value;
        return sum==6 && result.Length==3 ? 0 : 1;
    }
}
