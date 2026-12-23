static class Program
{
    static int Compute(int rounds)
    {
        int value = 7;
        int sum = 0;
        for (int i = 0; i < rounds; i++)
        {
            value = (value * 17 + i % 31) % 1009;
            sum = (sum + value) % 65521;
        }
        return sum;
    }

    static int Main() => Compute(5000000);
}
