using System;
using Sharpest.Text;

public static class Utf16Kernels
{
    private static void Observe(int value,int selector,ref int cursor,ref int result)
    {
        if(cursor==selector)result=value;
        cursor++;
    }
    public static int Probe(ReadOnlySpan<char> source,int selector)
    {
        char[] input=new char[source.Length];for(int i=0;i<source.Length;i++)input[i]=source[i];
        var copied=Utf16String.FromChars(input);var adopted=Utf16String.FromArray(input);var clone=copied.Clone();
        char[] array=Utf16String.IntoArray(adopted);
        for(int i=0;i<array.Length;i++)array[i]=(char)(array[i]+1);
        int cursor=0,result=-999;
        Observe(copied.Length,selector,ref cursor,ref result);
        var span=copied.AsSpan();
        for(int i=0;i<copied.Length;i++){Observe(copied[i],selector,ref cursor,ref result);Observe(span[i],selector,ref cursor,ref result);}
        Observe(clone.Length,selector,ref cursor,ref result);
        for(int i=0;i<clone.Length;i++)Observe(clone[i],selector,ref cursor,ref result);
        Observe(array.Length,selector,ref cursor,ref result);
        for(int i=0;i<array.Length;i++)Observe(array[i],selector,ref cursor,ref result);
        Observe(Utf16String.Empty.Length,selector,ref cursor,ref result);
        return selector==-1?cursor:result;
    }
}
