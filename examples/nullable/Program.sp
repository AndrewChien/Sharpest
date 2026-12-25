readonly record struct ParseError(int Column, int Code, int Position);

static class Program
{
    static bool TryRead(int input, out int? value, out ParseError? error)
    {
        if (input < 0)
        {
            value = null;
            error = new ParseError(2, 1, 7);
            return false;
        }
        value = input;
        error = null;
        return true;
    }

    static int Main()
    {
        int? value;
        ParseError? error;
        if (!TryRead(7, out value, out error) || error is not null) return 1;
        if ((value ?? 0) != 7) return 2;
        if (TryRead(-1, out value, out error) || value is not null) return 3;
        return error switch { null => 4, ParseError detail => detail.Position == 7 ? 0 : 5 };
    }
}
