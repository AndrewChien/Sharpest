static class Kernels
{
    public static int Fold(int value, int rounds)
    {
        for (int i = 0; i < rounds; i++) value = Mix(value);
        return value;

        static int Mix(int input) => unchecked(input * 17 + 3);
    }
}
