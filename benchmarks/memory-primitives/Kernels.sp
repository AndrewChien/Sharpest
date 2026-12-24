using System;

namespace Sharpest.MemoryBench
{
    public static class Kernels
    {
        public static int Fill(int count,int value)
        {
            if(count<0 || count>262144) return -1;
            byte[] bytes=new byte[count+32];
            for(int i=0;i<bytes.Length;i++) bytes[i]=(byte)(i*73+19);
            FillBytes(bytes.AsSpan().Slice(16,count),value);
            int result=0;
            for(int i=0;i<bytes.Length;i++) result=(result+(i+1)*bytes[i])&65535;
            return result;
        }

        private static void FillBytes(Span<byte> bytes,int value)
        {
            for(int i=0;i<bytes.Length;i++) bytes[i]=(byte)value;
        }
    }
}
