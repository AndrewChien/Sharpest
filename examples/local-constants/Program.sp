using System;

enum Kind : byte { Data = 1, End = 2 }

static class Program
{
    static int Main()
    {
        const int Count = 3, Last = Count - 1;
        const byte Expected = 7;
        const Kind Kind = Kind.Data;
        Span<int> values = stackalloc int[Count] { 3, 5, Expected };
        int result = values[Last] switch
        {
            Expected => 0,
            _ => 1
        };
        return Kind == Kind.Data ? result : 2;
    }
}
