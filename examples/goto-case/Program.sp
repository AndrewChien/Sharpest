static class Commands
{
    public const string Read = "read";
}

static class Program
{
    static int Decode(in string command)
    {
        int flags = 0;
        switch (command)
        {
            case "r":
                goto case Commands.Read;
            case Commands.Read:
                flags = 1;
                goto default;
            default:
                return flags;
        }
    }

    static int Main()
    {
        string command = "r";
        return Decode(in command) == 1 &&
            Decode("read") == 1 && Decode("unknown") == 0 ? 0 : 1;
    }
}
