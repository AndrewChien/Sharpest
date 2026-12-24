using System;

namespace Sharpest.StringBench
{
    public static class CostKernels
    {
        public static int Construct(int prefix,int packed,int width,int suffix)
        {
            byte[] bytes=new byte[prefix+width+suffix];
            for(int i=0;i<bytes.Length;i++) bytes[i]=(byte)(65+(i&15));
            for(int i=0;i<width;i++) bytes[prefix+i]=(byte)(packed>>(8*i));
            var result=string.FromUtf8(bytes);
            if(result.IsErr) return ~result.UnwrapErr();
            string text=result.Unwrap();
            return text.ByteLength*8+text.RuneCount;
        }

        public static int Compare(int length,int kind)
        {
            if(length<0) return -1;
            byte[] left=new byte[length];
            byte[] right=new byte[length];
            for(int i=0;i<length;i++) { left[i]=(byte)(65+(i&15)); right[i]=left[i]; }
            if(kind>0 && length>0)
            {
                int index=kind==1 ? length-1 : kind==2 ? 0 : length/2;
                right[index]=90;
            }
            string a=string.FromUtf8(left).Unwrap();
            string b=string.FromUtf8(right).Unwrap();
            return a==b ? 1 : 0;
        }
    }
}
