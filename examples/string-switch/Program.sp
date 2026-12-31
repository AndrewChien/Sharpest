static class Commands
{
    public const string Read = "read", Write = "write";
}

static class Program
{
    static int Decode(in string command, bool allowWrite) => command switch
    {
        Commands.Read or "r" => 1,
        Commands.Write or "w" when allowWrite => 2,
        "" => 0,
        not (Commands.Read or "r" or Commands.Write or "w" or "") => -1,
        _ => -2
    };

    static int Main()
    {
        string command = "read";
        if (Decode(in command, false) != 1 || Decode("write", false) != -2 ||
            Decode("unknown", true) != -1) return 1;

        switch (command)
        {
            case Commands.Read:
            case "r":
                return 0;
            default:
                return 2;
        }
    }
}
