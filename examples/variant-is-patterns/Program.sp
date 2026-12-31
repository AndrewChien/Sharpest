using Sharpest;

class Leaf
{
    public int Value;
}

static class Program
{
    static int ErrorOrZero(in Result<Leaf, int> value)
    {
        if (value is not { IsErr: true, Error: < 0 and var error }) return 0;
        return -error;
    }

    static int Read(Option<Leaf> value)
    {
        if (value is { IsSome: true, Value: Leaf }) return value.Unwrap().Value;
        return 0;
    }

    static int Main()
    {
        var outcome = Result<Leaf, int>.Err(-7);
        if (ErrorOrZero(in outcome) != 7 || outcome.UnwrapErr() != -7) return 1;

        var number = Option<int>.Some(7);
        if (number is not { IsSome: true, Value: > 0 and var snapshot }) return 2;
        number = Option<int>.Some(8);
        if (snapshot != 7 || number.Unwrap() != 8) return 3;

        var empty = Option<bool>.None;
        if (empty is { IsSome: true, Value: true or false }) return 4;
        if (empty is var whole) { }
        if (!whole.IsNone) return 5;

        return Read(Option<Leaf>.Some(new() { Value = 7 })) == 7 ? 0 : 6;
    }
}
