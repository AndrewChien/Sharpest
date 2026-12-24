using System;

namespace Sharpest.StringBench
{
    public static class Kernels
    {
        public static int Construct4(int packed,int length,int unused)
        {
            byte[] bytes=new byte[length];
            for(int i=0;i<length;i++) bytes[i]=(byte)(packed>>(8*i));
            var result=string.FromUtf8(bytes);
            if(result.IsErr) return ~result.UnwrapErr();
            string text=result.Unwrap();
            return text.ByteLength*8+text.RuneCount;
        }

        public static int Scan(int length,int kind)
        {
            if(length<0) return -1;
            byte[] bytes=new byte[length];
            string chinese="中";
            string mixed="A中😀e\u0301\0";
            var c=chinese.AsBytes();
            var m=mixed.AsBytes();
            for(int i=0;i<length;i++)
                bytes[i]=kind==0 || kind==3 ? (byte)(65+(i&15))
                    : kind==1 ? c[i%c.Length] : kind==2 ? m[i%m.Length] : (byte)(i*73+19);
            if(kind==3 && length>0) bytes[length-1]=255;
            var result=string.FromUtf8(bytes);
            if(result.IsErr) return ~result.UnwrapErr();
            string text=result.Unwrap();
            return text.RuneCount;
        }

        public static int Equal(int length,int kind)
        {
            byte[] left=new byte[length];
            byte[] right=new byte[length];
            for(int i=0;i<length;i++) { left[i]=(byte)(65+(i&15)); right[i]=left[i]; }
            if((kind&1)!=0 && length>0) right[length-1]=90;
            string a=string.FromUtf8(left).Unwrap();
            string b=string.FromUtf8(right).Unwrap();
            return a==b ? 1 : 0;
        }

        public static int Literal(int kind,int unused)
        {
            string text=kind==0 ? "" : kind==1 ? "中" : kind==2 ? "A中😀e\u0301\0" : kind==3 ? "\0" : "é";
            return text.ByteLength*8+text.RuneCount;
        }
    }
}
