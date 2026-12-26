using System;

static class Program
{
    public static int Main()
    {
        char[] text={'a','b','\r','\n','c'};
        ReadOnlySpan<char> remaining=text;
        int terminator=remaining.IndexOfAny('\r','\n');
        if(terminator!=2)return 1;
        if(remaining[(terminator+2)..].IndexOfAny('\r','\n')!=-1)return 2;
        if(ReadOnlySpan<char>.Empty.IndexOfAny('\r','\n')!=-1)return 3;
        return 0;
    }
}
