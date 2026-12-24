using System;

namespace Sharpest.StringBench
{
    public static class BlockKernels
    {
        public static int CompareUtf8At(int scalars,int index,int difference)
        {
            byte[] left=new byte[scalars*4];
            byte[] right=new byte[scalars*4];
            for(int i=0;i<scalars;i++)
            {
                int offset=i*4;
                left[offset]=240;
                left[offset+1]=144;
                left[offset+2]=(byte)(128+((i>>6)&63));
                left[offset+3]=(byte)(128+(i&63));
                for(int j=0;j<4;j++) right[offset+j]=left[offset+j];
            }
            if(index>=0) right[index*4+3]=(byte)(128+((index+difference)&63));
            string a=string.FromUtf8(left).Unwrap();
            string b=string.FromUtf8(right).Unwrap();
            return a==b ? 1 : 0;
        }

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
