namespace Sharpest.Variants;

struct Pair { public int X; public int Y; }

public static class Recursive
{
    static Option<Pair> Visit(int input,int depth)
    {
        if(depth<=0)
        {
            if((input&15)==0) return Option<Pair>.None;
            return Option<Pair>.Some(new() { X=(3*input+1)&65535,Y=(5*input+7)&65535 });
        }
        var result=Visit(input+1,depth-1);
        if(result.IsNone) return Option<Pair>.None;
        Pair value=result.Unwrap();
        value.X=(value.X+input)&65535;
        return Option<Pair>.Some(value);
    }

    public static int Run(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            int input=(seed+17*i)&65535;
            var result=Visit(input,5+(input&3));
            if(result.IsSome) { Pair value=result.Unwrap(); total+=value.X+3*value.Y; }
            else total+=31;
        }
        return total&65535;
    }
}
