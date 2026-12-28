using System;

static class Program
{
    public static int Main()
    {
        char[] text={'k','e','y','=','v','a','l','u','e'};
        ReadOnlySpan<char> line=text;
        int separator=line.IndexOf('=');
        if(separator!=3)return 1;
        if(line[(separator+1)..].IndexOf('=')!=-1)return 2;
        if(ReadOnlySpan<char>.Empty.IndexOf('=')!=-1)return 3;
        Span<byte> bytes=stackalloc byte[]{0,128,255};
        if(bytes.IndexOf(value:(byte)255)!=2)return 4;
        return 0;
    }
}
