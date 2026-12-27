using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class Api
{
    public static int Range(int length,int seed)
    {
        char[] a=new char[length];
        for(int i=0;i<length;i++)a[i]=(char)(seed+i*31);
        int start=length/3,end=length-length/4;
        var b=a[start..end];
        if(length>0)a[0]=(char)(a[0]^85);
        if(b.Length>0)b[0]=(char)(b[0]^170);
        int result=length+(length>0?a[0]:0);
        for(int i=0;i<b.Length;i++)result=(result*31)^b[i];
        return result;
    }
    public static int Span(int length,int seed)
    {
        char[] a=new char[length];
        for(int i=0;i<length;i++)a[i]=(char)(seed+i*31);
        int start=length/3,end=length-length/4;
        ReadOnlySpan<char> view=a;
        var b=view[start..end].ToArray();
        if(length>0)a[0]=(char)(a[0]^85);
        if(b.Length>0)b[0]=(char)(b[0]^170);
        int result=length+(length>0?a[0]:0);
        for(int i=0;i<b.Length;i++)result=(result*31)^b[i];
        return result;
    }
    public static int List(int length,int seed)
    {
        List<char> a=new(length+7);
        for(int i=0;i<length;i++)a.Add((char)(seed+i*31));
        var b=a.ToArray();
        if(length>0)a[0]=(char)(a[0]^85);
        if(b.Length>0)b[0]=(char)(b[0]^170);
        int result=length+(length>0?a[0]:0);
        for(int i=0;i<b.Length;i++)result=(result*31)^b[i];
        return result;
    }
    public static int ListSpan(int length,int seed)
    {
        List<char> a=new(length+7);
        for(int i=0;i<length;i++)a.Add((char)(seed+i*31));
        var b=CollectionsMarshal.AsSpan(a).ToArray();
        if(length>0)a[0]=(char)(a[0]^85);
        if(b.Length>0)b[0]=(char)(b[0]^170);
        int result=length+(length>0?a[0]:0);
        for(int i=0;i<b.Length;i++)result=(result*31)^b[i];
        return result;
    }
    public static int FromEnd(int length,int seed)
    {
        char[] a=new char[length];
        for(int i=0;i<length;i++)a[i]=(char)(seed+i*31);
        int result=length;
        for(int i=1;i<=length;i++)result=(result*31)^a[^i];
        return result;
    }
    public static int Index(int length,int seed)
    {
        char[] a=new char[length];
        for(int i=0;i<length;i++)a[i]=(char)(seed+i*31);
        int result=length;
        for(int i=1;i<=length;i++)result=(result*31)^a[a.Length-i];
        return result;
    }
}
