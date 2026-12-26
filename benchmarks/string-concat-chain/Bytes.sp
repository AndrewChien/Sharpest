using System;

public static class ChainBytes
{
    private static string Make(int count,int kind)
    {
        byte[] bytes=new byte[count*(kind==0?1:4)];
        for(int i=0;i<count;i++)
        {
            if(kind==0)bytes[i]=(byte)((i*73+kind*19)&127);
            else
            {
                int value=(i+kind*13)&4095;
                bytes[i*4]=240;
                bytes[i*4+1]=144;
                bytes[i*4+2]=(byte)(128+(value>>6));
                bytes[i*4+3]=(byte)(128+(value&63));
            }
        }
        return string.FromUtf8(bytes).Unwrap();
    }

    private static string Join(in string a,int shape)
    {
        if(shape==0)return "A"+a+"\0中";
        if(shape==1)return a+("B"+a);
        if(shape==2)return (a+"B")+("C"+a);
        return default(string)+a+default(string);
    }

    public static int ReadByte(int specification,int index)
    {
        string a=Make(specification>>3,(specification>>2)&1);
        string text=Join(a,specification&3);
        var bytes=text.AsBytes();
        if(index<0)return bytes.Length;
        return index<bytes.Length?bytes[index]:-1;
    }
}
