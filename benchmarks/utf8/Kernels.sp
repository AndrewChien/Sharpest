using System;

namespace Sharpest.TextBench
{
    public static class Kernels
    {
        // Fixed four-byte ABI adapters are correctness probes, not speed kernels.
        public static int Decode4(int packed, int length, int start)
        {
            byte[] bytes={ (byte)packed,(byte)(packed>>8),(byte)(packed>>16),(byte)(packed>>24) };
            ReadOnlySpan<byte> data=bytes;
            var input=data.Slice(0,length);
            int offset=start;
            int scalar;
            bool ok=Sharpest.Text.Utf8.TryDecodeNext(input,ref offset,out scalar);
            if (ok) return scalar | ((offset-start)<<21);
            return offset==start && scalar==0 ? -1 : -2;
        }

        public static int Count4(int packed, int length, int unused)
        {
            byte[] bytes={ (byte)packed,(byte)(packed>>8),(byte)(packed>>16),(byte)(packed>>24) };
            ReadOnlySpan<byte> data=bytes;
            int count,error;
            bool ok=Sharpest.Text.Utf8.TryCountRunes(data.Slice(0,length),out count,out error);
            if (ok) return error==-1 ? count : -100;
            return count==0 ? ~error : -100;
        }

        public static byte Pattern(int index, int kind)
        {
            if (kind==0 || kind==3) return (byte)(65+(index&15));
            if (kind==1) return (index%3) switch { 0=>(byte)228, 1=>(byte)184, _=>(byte)173 };
            if (kind==2) return (index%12) switch
            {
                0=>(byte)65, 1=>(byte)228, 2=>(byte)184, 3=>(byte)173,
                4=>(byte)240, 5=>(byte)159, 6=>(byte)152, 7=>(byte)128,
                8=>(byte)101, 9=>(byte)204, 10=>(byte)129, _=>(byte)0
            };
            return (byte)(index*73+19);
        }

        public static int Scan(int length, int kind)
        {
            if (length<0) return -1;
            byte[] bytes=new byte[length];
            for (int i=0;i<length;i++) bytes[i]=Pattern(i,kind);
            if (kind==3 && length>0) bytes[length-1]=255;
            int count,error;
            bool ok=Sharpest.Text.Utf8.TryCountRunes(bytes,out count,out error);
            return ok ? count : ~error;
        }

        public static int Sum(int length, int kind)
        {
            if (length<0) return -1;
            byte[] bytes=new byte[length];
            for (int i=0;i<length;i++) bytes[i]=Pattern(i,kind);
            if (kind==3 && length>0) bytes[length-1]=255;
            ReadOnlySpan<byte> data=bytes;
            int offset=0,sum=0;
            while (offset<data.Length)
            {
                int scalar;
                if (!Sharpest.Text.Utf8.TryDecodeNext(data,ref offset,out scalar)) return ~offset;
                sum=(sum+scalar)&65535;
            }
            return sum;
        }
    }
}
