using Sharpest;

class Item { public int Value; }
static class Program
{
    static Result<Item,int> Create(int value) => value switch
    {
        <0 => Result<Item,int>.Err(7),
        var n => Result<Item,int>.Ok(new() { Value=n })
    };

    static int Read(int value)
    {
        var result=Create(value);
        return result.IsOk switch
        {
            true => result.Unwrap().Value,
            false => result.UnwrapErr()
        };
    }

    static int Main()
    {
        int answer=Read(-1)+Read(7);
        return answer switch { 14=>0, _=>1 };
    }
}
