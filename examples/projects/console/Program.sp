using Demo;

static class Program
{
    static int Main()
    {
        int[] values = [1, 3, 7, 9];
        return Numbers.Sum(values.AsSpan(1..^1)) == 10 ? 0 : 1;
    }
}
