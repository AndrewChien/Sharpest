static class Program
{
    public static int Run(int count) => count + 1;
    public static int Main() => Run(16) == 17 ? 0 : 1;
}
