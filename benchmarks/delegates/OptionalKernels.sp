using System.Runtime.CompilerServices;

delegate int Transform(int value, int amount = 3);

static class Kernels
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Plus(int value, int amount) => unchecked(value + amount);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Double(int value, int amount) => unchecked(value * 2);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Apply(Transform transform, int value) => transform(value);

    public static int Select(int selector, int value)
    {
        Transform transform = selector == 0 ? Plus : Double;
        return Apply(transform, value);
    }
}
