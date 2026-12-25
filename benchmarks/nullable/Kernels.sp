public readonly record struct ParseError(int Record, int Line, int Column, int Code, int Position);

static class NullableKernels
{
    public static int Select(int present, int value, int fallback)
    {
        int? item = present != 0 ? value : null;
        return item ?? fallback;
    }

    public static int Error(int code, int position, int record, int line)
    {
        ParseError? error = code == 0 ? null : new ParseError(record, line, 3, code, position);
        return error switch { null => 0, ParseError detail => detail.Record ^ detail.Line ^ detail.Column ^ detail.Code ^ detail.Position };
    }
}
