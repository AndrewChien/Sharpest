using System.Runtime.CompilerServices;

delegate T Transform<T>(T value);

static class Kernels
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static T Keep<T>(T value) => value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static T Zero<T>(T value) where T : unmanaged => default;

    [MethodImpl(MethodImplOptions.NoInlining)]
    static T Apply<T>(Transform<T> transform, T value) => transform(value);

    public static int Select(int selector, int value)
    {
        Transform<int> transform = selector == 0 ? Keep : Zero;
        return Apply(transform, value);
    }
}
