using Pair = (int Left, int Right);
using Ops = Operations.Numbers;
using View = System.ReadOnlySpan<int>;
using Maybe = Sharpest.Option<int>;
using Text = string;

static class Program
{
    static int Main()
    {
        IntBox box = new() { Value = 7 };
        M::Item item = new() { Value = Ops.Keep(box.Value) };
        Pair pair = (3, 4);
        Number sum = pair.Left + pair.Right;
        View empty = View.Empty;
        Maybe result = Maybe.Some(item.Value);
        Text text = Text.FromUtf8(new byte[] { 55 }).Unwrap();
        return sum == result.Unwrap() && empty.Length == 0 && text.ByteLength == 1 ? 0 : 1;
    }
}
