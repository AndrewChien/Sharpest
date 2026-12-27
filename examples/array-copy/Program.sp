using System.Collections.Generic;

static class Program
{
    static int Main()
    {
        int[] values={3,5,7,9};
        var middle=values[1..^1];
        middle[^1]=11;
        if(values[^2]!=7||middle[0]!=5||middle[^1]!=11)return 1;

        List<int> list=new(7);
        list.Add(3);list.Add(5);
        var copy=list.ToArray();
        list[0]=13;
        if(copy.Length!=2||copy[0]!=3||copy[^1]!=5||list.Count!=2)return 2;

        values=values[1..];
        return values.Length==3&&values[^1]==9?0:3;
    }
}
