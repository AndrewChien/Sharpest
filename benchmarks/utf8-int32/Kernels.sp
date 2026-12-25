using System;

namespace Sharpest.Int32Parsing
{
    public static class Kernels
    {
        // Packed bytes are correctness adapters, not parser speed kernels.
        public static int Packed(int a,int b,int c,int d,int length,int part)
        {
            byte[] data={ (byte)a,(byte)(a>>8),(byte)(a>>16),(byte)(a>>24),
                (byte)b,(byte)(b>>8),(byte)(b>>16),(byte)(b>>24),
                (byte)c,(byte)(c>>8),(byte)(c>>16),(byte)(c>>24),
                (byte)d,(byte)(d>>8),(byte)(d>>16),(byte)(d>>24) };
            ReadOnlySpan<byte> view=data;
            int value=123;
            bool ok=Sharpest.Text.Utf8Parser.TryParseInt32(view.Slice(0,length),out value);
            return part==0 ? (ok ? 1 : 0) : value;
        }

        public static int Zeros(int length,int kind)
        {
            if (length<0) return -2;
            byte[] data=new byte[length];
            for (int i=0;i<length;i++) data[i]=48;
            if (length>0)
            {
                if (kind==1 || kind==3) data[length-1]=55;
                if (kind==2) data[length-1]=120;
                if (kind==3) data[0]=45;
            }
            int value=123;
            bool ok=Sharpest.Text.Utf8Parser.TryParseInt32(data,out value);
            if (!ok) return value==0 ? -1 : -3;
            return value;
        }
    }
}
