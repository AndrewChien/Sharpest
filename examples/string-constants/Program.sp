static class Labels
{
    public const string Prefix = "Sharp", Name = Prefix + "est";
    public const string Greeting = $"<{Name}>";
    public const bool Matches = Name == "Sharpest";
}

static class Program
{
    static string Read(string label = Labels.Greeting) => label;

    static int Main()
    {
        const string Expected = "<Sharpest>";
        string first = Read(), second = Read();
        first += "!";
        return Labels.Matches && first == Expected + "!" &&
            second == Expected && Labels.Greeting == Expected ? 0 : 1;
    }
}
