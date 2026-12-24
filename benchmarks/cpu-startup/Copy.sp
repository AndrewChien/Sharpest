static class Program
{
    public static int Run(int count)
    {
        string text = default;
        for (int i = 0; i < count; i++) text = text + "x";
        return text.ByteLength;
    }

    public static int Main() => Run(17) == 17 ? 0 : 1;
}
