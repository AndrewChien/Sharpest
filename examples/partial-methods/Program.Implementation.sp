using Number = int;

static partial class Program
{
    private static partial U Echo<U>(U input) where U : unmanaged => input;
    private static partial int Read(Number other) => other;
}
