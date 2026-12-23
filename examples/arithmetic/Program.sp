static class Program
{
    static int Square(int value) => value * value;

    static int Main()
    {
        int sum = 0;
        for (int i = 1; i <= 5; i++)
        {
            sum += Square(i);
        }
        return sum; // 55：通过原生进程退出码或 interpret 命令查看。
    }
}
