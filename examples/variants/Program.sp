using System.Collections.Generic;

class Node { public int Value; }

static class Program
{
    static Result<List<Node>,int> Build(int count,int failAt)
    {
        List<Node> values=new(count);
        for(int i=0;i<count;i++)
        {
            if(i==failAt) return Result<List<Node>,int>.Err(i);
            values.Add(new() { Value=i+1 });
        }
        return Result<List<Node>,int>.Ok(values);
    }

    static Option<Node> Find(int value)
    {
        if(value<0) return Option<Node>.None;
        return Option<Node>.Some(new() { Value=value });
    }

    static int Main()
    {
        var failure=Build(4,2);
        if(!failure.IsErr || failure.UnwrapErr()!=2) return 1;
        var success=Build(3,-1);
        if(!success.IsOk) return 2;
        int sum=0;
        foreach(var value in success.Unwrap().IntoIter()) sum+=value.Value;
        var found=Find(sum);
        if(!found.IsSome || found.Unwrap().Value!=6) return 3;
        Option<bool>[] flags=new Option<bool>[2];
        flags[1]=Option<bool>.Some(false);
        if(!flags[0].IsNone || !flags[1].IsSome || flags[1].Unwrap()) return 4;
        return 0;
    }
}
