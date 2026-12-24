using System;

namespace Sharpest.StringBench
{
    public static class BlockKernels
    {
        public static int CompareAt(int length,int index,int difference)
        {
            byte[] left=new byte[length];
            byte[] right=new byte[length];
            for(int i=0;i<length;i++) { left[i]=(byte)((i*73+19)&127); right[i]=left[i]; }
            if(index>=0) right[index]=(byte)((right[index]+difference)&127);
            string a=string.FromUtf8(left).Unwrap();
            string b=string.FromUtf8(right).Unwrap();
            return a==b ? 1 : 0;
        }
    }
}
