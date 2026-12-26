using System;

static class Program
{
    static int Main()
    {
        char[] storage={'x','Y','e','s',(char)0,(char)55296,'x'};
        char[] token={'Y','e','s',(char)0,(char)55296};
        ReadOnlySpan<char> input=storage;
        if(!input[1..^1].SequenceEqual(token)) return 1;
        if(input[1..^1].SequenceEqual(token.AsSpan(0,4))) return 2;
        if(!ReadOnlySpan<char>.Empty.SequenceEqual(input[..0])) return 3;
        int[] values={3,5,7};
        Span<int> view=values;
        if(!view.SequenceEqual(view)) return 4;
        values[0]=11;
        token[0]='N';
        return values[0]==11&&token[0]=='N'?0:5;
    }
}
