using System;

public static class Search
{
    public static int Chars(ReadOnlySpan<char> source,int value)=>source.IndexOf((char)value);
    public static int Bytes(ReadOnlySpan<byte> source,int value)=>source.IndexOf((byte)value);
}
