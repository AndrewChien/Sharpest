using System;

public static class LiteralConcatKernels
{
    private static string Text(int kind)
    {
        if(kind==0)return "A"+"B";
        if(kind==1)return "A\0"+"中😀";
        if(kind==2)return "e"+"\u0301";
        if(kind==3)return @"A\B"+@"中""C";
        if(kind==4)return ""+"";
        if(kind==5)return "A"+"中"+"😀"+"\0";
        if(kind==6)return "A"+("中"+("😀"+"\0"));
        if(kind==7)return "0123456789abcdef"+"0123456789abcdef"+"0123456789abcdef"+"0123456789abcdef";
        return "";
    }

    private static int Hash(in string text,int seed)
    {
        int value=seed;
        foreach(byte b in text.AsBytes())value=value*16777619^b;
        return value;
    }

    public static int ReadByte(int kind,int index)
    {
        string text=Text(kind);
        var bytes=text.AsBytes();
        if(index<0)return bytes.Length;
        return index<bytes.Length?bytes[index]:-1;
    }

    public static int Literal(int kind,int seed)
    {
        string text=Text(kind);
        return Hash(text,seed);
    }

    public static int Dynamic(int length,int seed)
    {
        byte[] bytes=new byte[length];
        for(int i=0;i<length;i++)bytes[i]=(byte)(32+((i+seed)&63));
        string text=string.FromUtf8(bytes).Unwrap();
        return Hash(text,seed);
    }
}
