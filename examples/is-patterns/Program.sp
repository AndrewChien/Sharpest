static class Commands
{
    public const string Read = "read";
}

static class Program
{
    static bool IsRead(in string command) => command is Commands.Read or "r";

    static bool IsDigit(char value) => value is >= '0' and <= '9';

    static int Main()
    {
        string command = "read";
        byte level = 128;
        if (!IsRead(in command) || level is < 1 or > 200) return 1;
        if (!IsDigit('7') || IsDigit('A')) return 2;
        if (command is not (Commands.Read or "r")) return 3;

        // Matching borrows the text, so its owner can still be transferred.
        string selected = command;
        return selected is Commands.Read ? 0 : 4;
    }
}
