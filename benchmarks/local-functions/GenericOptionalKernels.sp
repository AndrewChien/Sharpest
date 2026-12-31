static class Kernels
{
    public static int Fold(int value, int rounds)
    {
        for (int i = 0; i < rounds; i++) value = Keep(unchecked(value * 17 + 3));
        return value;

        static T Keep<T>(T input, bool useInput = true, T fallback = default(T)) where T : unmanaged => useInput ? input : fallback;
    }
}
