using Sharpest;
using System.Collections.Generic;

namespace Sharpest.VariantPatterns;
class Leaf { public int Value; }
struct Numbers { public int First; public int Second; }
struct Owner { public Leaf Child; public int Tag; }
public static class Kernels
{
    static Option<int> Find(int value) => (value&7)==0 ? Option<int>.None : Option<int>.Some((3*value+1)&65535);
    static Result<Numbers,int> Make(int value) => (value&15)==0 ? Result<Numbers,int>.Err(31)
        : Result<Numbers,int>.Ok(new() { First=(3*value+1)&65535, Second=(5*value+7)&65535 });
    static Result<Owner,int> Own(int value) => (value&7)==0 ? Result<Owner,int>.Err(31)
        : Result<Owner,int>.Ok(new() { Child=new() {Value=(3*value+1)&65535}, Tag=value });
    static Result<Leaf,int> Node(int value) => (value&7)==0 ? Result<Leaf,int>.Err(value)
        : Result<Leaf,int>.Ok(new() {Value=(3*value+1)&65535});

    public static int Scalar(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
            total+=Find((seed+17*i)&65535) switch
            { {IsSome:true,Value:var value}=>value, {IsNone:true}=>31 };
        return total&65535;
    }

    public static int Fields(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
            total+=Make((seed+17*i)&65535) switch
            { {IsOk:true,Value:var value}=>value.First+3*value.Second, {IsErr:true,Error:var error}=>error };
        return total&65535;
    }

    public static int Guarded(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
            total+=Own((seed+17*i)&65535) switch
            {
                {IsOk:true,Value:var value} when (value.Child.Value&1)==0=>value.Child.Value+value.Tag,
                {IsOk:true,Value:var value}=>value.Child.Value^value.Tag,
                {IsErr:true,Error:var error}=>error
            };
        return total&65535;
    }

    public static int Retained(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            int value=(seed+17*i)&65535;
            int count=3+(value&7);
            List<Leaf> values=new(count);
            for(int j=0;j<count;j++)
            {
                Leaf node=Node((value+13*j)&65535) switch
                { {IsOk:true,Value:var item}=>item, {IsErr:true,Error:var error}=>new() {Value=error+7} };
                values.Add(node);
            }
            foreach(var item in values) total+=item.Value;
        }
        return total&65535;
    }
}
