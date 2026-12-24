using Sharpest;

namespace Sharpest.SwitchExpressions;

class Leaf { public int Value; }
struct Owner { public Leaf Child; public int Tag; }
public static class Kernels
{
    public static int Dense(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            int value=(seed+17*i)&65535;
            int result=(value&7) switch { 0=>11, 1=>23, 2=>7, 3=>19, 4=>41, 5=>3, 6=>31, _=>13 };
            total+=result;
        }
        return total&65535;
    }

    public static int Ranges(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            int value=(seed+17*i)&65535;
            total+=value switch
            {
                <64 => value*3,
                >=128 and <512 => value^85,
                not (<1024 or >4095) => value+7,
                var n when (n&1)==0 => n>>1,
                _ => value*5
            };
        }
        return total&65535;
    }

    public static int Guarded(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0,marker=0;
        for(int i=0;i<rounds;i++)
        {
            int value=(seed+17*i)&65535;
            total+=value switch
            {
                <4 when (marker=marker+1)>0 => marker,
                var n when (marker=marker+2)<0 => n+1,
                _ => value+marker
            };
            marker&=255;
        }
        return total&65535;
    }

    static Result<Owner,int> Make(int value) => value switch
    {
        var n when (n&7)==0 => Result<Owner,int>.Err(31),
        _ => Result<Owner,int>.Ok(new() { Child=new() { Value=(3*value+1)&65535 }, Tag=value })
    };

    public static int Owned(int rounds,int seed)
    {
        if(rounds<0) return -1;
        int total=0;
        for(int i=0;i<rounds;i++)
        {
            var value=Make((seed+17*i)&65535);
            total+=value.IsOk switch { true=>value.Unwrap().Child.Value, false=>value.UnwrapErr() };
        }
        return total&65535;
    }
}
