using System;

public static class Search
{
    public static int Chars(ReadOnlySpan<char> source,int first,int second)=>source.IndexOfAny((char)first,(char)second);
    public static int Bytes(ReadOnlySpan<byte> source,int first,int second)=>source.IndexOfAny((byte)first,(byte)second);
    public static int ScalarChars(ReadOnlySpan<char> source,int first,int second)
    {
        char a=(char)first,b=(char)second;
        for(int i=0;i<source.Length;i++)if(source[i]==a||source[i]==b)return i;
        return -1;
    }
    public static int ScalarBytes(ReadOnlySpan<byte> source,int first,int second)
    {
        byte a=(byte)first,b=(byte)second;
        for(int i=0;i<source.Length;i++)if(source[i]==a||source[i]==b)return i;
        return -1;
    }
}
