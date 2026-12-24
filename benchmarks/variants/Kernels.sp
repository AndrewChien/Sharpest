using System.Collections.Generic;
namespace Sharpest.Variants;

struct Point { public int X; public int Y; }
class Node { public int Value; }
struct Owner { public Node Child; public int Tag; }
struct Flags { public bool Flag; public int Value; }

public static class Kernels
{
    static Option<bool> MakeFlag(int input)
    {
        if ((input&7)==0) return Option<bool>.None;
        return Option<bool>.Some((input&1)!=0);
    }
    static Option<Owner> MaybeOwner(int input)
    {
        if ((input&15)==0) return Option<Owner>.None;
        return Option<Owner>.Some(new() { Child=new() { Value=(input*3+1)&65535 },Tag=(input*5+7)&65535 });
    }
    static Option<int> Fold(int input)
    {
        if ((input&7)==0) return Option<int>.None;
        return Option<int>.Some((input*3+1)&65535);
    }
    static Option<Point> MakePoint(int input)
    {
        if ((input&15)==0) return Option<Point>.None;
        return Option<Point>.Some(new() { X=(input*3+1)&65535,Y=(input*5+7)&65535 });
    }
    static Option<Node> MakeNode(int input)
    {
        if ((input&7)==0) return Option<Node>.None;
        return Option<Node>.Some(new() { Value=(input*3+1)&65535 });
    }
    static Result<Owner,Node> MakeOwner(int input)
    {
        if ((input&15)==0) return Result<Owner,Node>.Err(new() { Value=31 });
        return Result<Owner,Node>.Ok(new() { Child=new() { Value=(input*3+1)&65535 },Tag=(input*5+7)&65535 });
    }
    static Result<List<Node>,int> Build(int count,int failAt,int baseValue)
    {
        List<Node> values=new(count);
        for(int i=0;i<count;i++)
        {
            if(i==failAt) return Result<List<Node>,int>.Err(31);
            values.Add(new() { Value=(baseValue+17*i)&65535 });
        }
        return Result<List<Node>,int>.Ok(values);
    }
    public static int Boolean(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            var value=MakeFlag((seed+17*i)&65535);
            total+=value.IsSome ? value.Unwrap() ? 17 : 7 : 31;
        }
        return total&65535;
    }
    public static int Embedded(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            var value=MaybeOwner((seed+17*i)&65535);
            if(value.IsSome) { Owner o=value.Unwrap(); total+=o.Child.Value+3*o.Tag; }
            else total+=31;
        }
        return total&65535;
    }
    public static int Scalar(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            var value=Fold((seed+17*i)&65535);
            total+=value.IsSome ? value.Unwrap() : 31;
        }
        return total&65535;
    }
    public static int Fields(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            var value=MakePoint((seed+17*i)&65535);
            if(value.IsSome) { Point p=value.Unwrap(); total+=p.X+3*p.Y; }
            else total+=31;
        }
        return total&65535;
    }
    public static int Niche(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            var value=MakeNode((seed+17*i)&65535);
            total+=value.IsSome ? value.Unwrap().Value : 31;
        }
        return total&65535;
    }
    public static int Both(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            var value=MakeOwner((seed+17*i)&65535);
            if(value.IsOk) { Owner o=value.Unwrap(); total+=o.Child.Value+3*o.Tag; }
            else total+=value.UnwrapErr().Value;
        }
        return total&65535;
    }
    public static int Owned(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            int baseValue=seed+i;
            var result=Build(3+(baseValue&7),(baseValue>>4)&15,baseValue);
            if(result.IsOk)
            {
                List<Node> values=result.Unwrap();
                for(int j=0;j<values.Count;j++) total+=(j+1)*values[j].Value;
            }
            else total+=result.UnwrapErr();
        }
        return total&65535;
    }
}
