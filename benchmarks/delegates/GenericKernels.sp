using System.Runtime.CompilerServices;

delegate T Transform<T>(T value);

static class Kernels
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Plus(int value) => unchecked(value + 3);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Double(int value) => unchecked(value * 2);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static T Apply<T>(Transform<T> transform, T value) => transform(value);

    public static int Select(int selector, int value)
    {
        Transform<int> transform = selector == 0 ? Plus : Double;
        return Apply(transform, value);
    }
}
