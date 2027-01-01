using M = System.Math;

static class Program
{
    static int Main()
    {
        byte first = 3, second = 7;
        short gain = -4;
        byte low = M.Min(val2: second, val1: first);
        short magnitude = M.Abs(gain);
        int bounded = M.Max(-10, M.Min(10, (int)gain));
        return low + magnitude == 7 && M.Sign(gain) == -1 &&
            bounded == -4 ? 0 : 1;
    }
}
