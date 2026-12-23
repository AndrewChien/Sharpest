namespace Examples;

static class Program
{
    static bool IsEven(int value) => value % 2 == 0;

    static int Main()
    {
        int sum = 0;
        int index = 0;
        while (index < 20)
        {
            index++;
            if (!IsEven(index)) continue;
            if (index > 10) break;
            sum += index;
        }
        return sum == 30 && index == 12 ? 0 : 1;
    }
}
