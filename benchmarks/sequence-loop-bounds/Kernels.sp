using System;
using System.Runtime.CompilerServices;

public static class Api
{
    static char[] Make(int length,int seed)
    {
        char[] values=new char[length];
        for(int i=0;i<length;i++)values[i]=(char)(seed+i*31);
        return values;
    }
    public static int Forward(int length,int seed)
    {
        var a=Make(length,seed);int result=length;
        for(int i=0;i<a.Length;i++)result=(result*31)^a[i];
        return result;
    }
    public static int Reverse(int length,int seed)
    {
        var a=Make(length,seed);int result=length;
        for(int i=a.Length-1;i>=0;i--)result=(result*31)^a[i];
        return result;
    }
    public static int Countdown(int length,int seed)
    {
        var a=Make(length,seed);int result=length;
        for(int i=a.Length;i>0;i--)result=(result*31)^a[^i];
        return result;
    }
    public static int SpanReverse(int length,int seed)
    {
        var a=Make(length,seed);ReadOnlySpan<char> s=a;int result=length;
        for(int i=0;i<s.Length;i++)result=(result*31)^s[^(i+1)];
        return result;
    }
    public static int SpanCountdown(int length,int seed)
    {
        var a=Make(length,seed);ReadOnlySpan<char> s=a;int result=length;
        for(int i=s.Length;i>0;i--)result=(result*31)^s[^i];
        return result;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static char Read(ReadOnlySpan<char> s,int index)=>s[index];
    public static int Control(int length,int seed)
    {
        var a=Make(length,seed);ReadOnlySpan<char> s=a;int result=length;
        for(int i=0;i<s.Length;i++)result=(result*31)^Read(s,i);
        return result;
    }
}
