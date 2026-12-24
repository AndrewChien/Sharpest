using System.Collections.Generic;

namespace Sharpest.OutParameters;

struct Point { public int X; public int Y; }
class Node { public int Value; }

public static class Kernels
{
    static bool TryFold(int input, out int value)
    {
        if ((input & 7) == 0) { value=0; return false; }
        value=(input*3+1)&65535;
        return true;
    }

    static bool TryPoint(int input, out Point value)
    {
        if ((input & 15) == 0) { value=new(); return false; }
        value.X=(input*3+1)&65535;
        value.Y=(input*5+7)&65535;
        return true;
    }

    static bool TryBuild(int count, int failAt, int baseValue, out List<Node> values)
    {
        values=new(count);
        for (int i=0; i<count; i++)
        {
            if (i==failAt) { values=new(); return false; }
            values.Add(new() { Value=(baseValue+17*i)&65535 });
        }
        return true;
    }

    public static int Scalar(int rounds, int seed)
    {
        if (rounds<0) return -1;
        int total=0;
        for (int i=0; i<rounds; i++)
        {
            int value;
            bool ok=TryFold((seed+17*i)&65535,out value);
            total+=ok ? value : 31;
        }
        return total&65535;
    }

    public static int Fields(int rounds, int seed)
    {
        if (rounds<0) return -1;
        int total=0;
        for (int i=0; i<rounds; i++)
        {
            Point value;
            bool ok=TryPoint((seed+17*i)&65535,out value);
            total+=ok ? value.X+3*value.Y : 31;
        }
        return total&65535;
    }

    public static int Owned(int rounds, int seed)
    {
        if (rounds<0) return -1;
        int total=0;
        for (int i=0; i<rounds; i++)
        {
            int baseValue=seed+i;
            int count=3+(baseValue&7);
            int failAt=(baseValue>>4)&15;
            List<Node> values;
            if (TryBuild(count,failAt,baseValue,out values))
            {
                for (int j=0; j<values.Count; j++) total+=(j+1)*values[j].Value;
            }
            else total+=31;
        }
        return total&65535;
    }
}
