class Fallback
{
    public int Value;
}

static class Program
{
    static bool ReadFallback(out Fallback value)
    {
        value = new() { Value = 7 };
        return true;
    }

    static int Decode(int value)
    {
        switch (value)
        {
            case int number when number > 0:
                return number;
            case <= 0 when ReadFallback(out var fallback):
                return fallback.Value;
            default:
                return 0;
        }
    }

    static bool IsRead(in string command, bool enabled)
    {
        switch (command)
        {
            case "read" or "r" when enabled:
                return true;
            default:
                return false;
        }
    }

    static int Main()
    {
        return Decode(3) == 3 && Decode(0) == 7 &&
            IsRead("r", true) && !IsRead("read", false) &&
            !IsRead("unknown", true) ? 0 : 1;
    }
}
