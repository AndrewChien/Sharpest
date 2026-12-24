using Sharpest;

class Item { public int Value; }
static class Program
{
    static Result<Item,int> Create(int value) => value switch
    {
        <0 => Result<Item,int>.Err(7),
        _ => Result<Item,int>.Ok(new() { Value=value })
    };

    static int Read(int value) => Create(value) switch
    {
        { IsOk:true, Value:var item } when item.Value>=0 => item.Value,
        { IsOk:true, Value:var item } => -item.Value,
        { IsErr:true, Error:var error } => error
    };

    static int Main() => Read(-1)+Read(7)==14 ? 0 : 1;
}
