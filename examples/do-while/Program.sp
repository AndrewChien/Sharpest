static class Program
{
    static int CountDigits(int value)
    {
        int count = 0;
        do
        {
            count++;
            value /= 10;
        } while (value != 0);
        return count;
    }

    static int Main()
    {
        int iterations = 0;
        int checks = 0;
        do
        {
            iterations++;
            if (iterations == 1) continue;
        } while (++checks < 3);

        int initialized;
        do { initialized = 7; } while (false);

        return CountDigits(0) == 1 && CountDigits(12345) == 5 &&
            iterations == 3 && checks == 3 && initialized == 7 ? 0 : 1;
    }
}
