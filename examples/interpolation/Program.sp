static class Program
{
    static string Message(int position, char character) =>
        $"Unexpected character '{character}' after closing quote at position {position}.";

    public static int Main()
    {
        string source = "A中";
        int number = -2147483648;
        bool ready = true;
        string text = $"{{{source}}}:{number}:{ready}";
        if (text != "{A中}:-2147483648:True") return 1;
        if (source != "A中") return 2;
        if (Message(4, 'x') != "Unexpected character 'x' after closing quote at position 4.") return 3;
        return 0;
    }
}
