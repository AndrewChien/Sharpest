using Sharpest;

class Leaf
{
    public int Value;
}

static class Program
{
    static int Read(Result<Leaf, int> value)
    {
        switch (value)
        {
            case { IsOk: true, Value: var leaf } when leaf.Value < 0: return 0;
            case { IsOk: true, Value: var leaf }: return leaf.Value;
            case { IsErr: true, Error: < 0 and var error }: return -error;
            case { IsErr: true }: return 0;
        }
    }

    static int Flag(Option<bool> value)
    {
        switch (value)
        {
            case { IsSome: true, Value: true }: return 1;
            case { IsSome: true, Value: false }: return 2;
            case { IsNone: true }: return 4;
        }
    }

    static int Take(Option<Leaf> value)
    {
        switch (value)
        {
            case { IsSome: true, Value: var leaf }: goto default;
            default: return 7;
        }
    }

    static int Main()
    {
        if (Read(Result<Leaf, int>.Ok(new() { Value = 7 })) != 7) return 1;
        if (Read(Result<Leaf, int>.Err(-7)) != 7) return 2;
        if (Read(Result<Leaf, int>.Err(0)) != 0) return 3;
        if (Flag(Option<bool>.Some(true)) != 1) return 4;
        if (Flag(Option<bool>.Some(false)) != 2 || Flag(Option<bool>.None) != 4) return 5;
        return Take(Option<Leaf>.Some(new() { Value = 1 })) == 7 ? 0 : 6;
    }
}
