using System;

namespace Sharpest.CompilerRuntime.Text
{
    public static class Operations
    {
        public static int CountRunes(in string text)
        {
            var bytes=text.AsBytes();
            int count=0;
            for (int i=0;i<bytes.Length;i++)
                if ((bytes[i]&192)!=128) count++;
            return count;
        }

        public static bool Equal(in string left, in string right)
        {
            if (left.ByteLength!=right.ByteLength) return false;
            var a=left.AsBytes();
            var b=right.AsBytes();
            int i=0;
            while (a.Length-i>=16)
            {
                var x=a.Slice(i,16);
                var y=b.Slice(i,16);
                int different=(x[0]^y[0])|(x[1]^y[1])|(x[2]^y[2])|(x[3]^y[3])
                    |(x[4]^y[4])|(x[5]^y[5])|(x[6]^y[6])|(x[7]^y[7])
                    |(x[8]^y[8])|(x[9]^y[9])|(x[10]^y[10])|(x[11]^y[11])
                    |(x[12]^y[12])|(x[13]^y[13])|(x[14]^y[14])|(x[15]^y[15]);
                if (different!=0) return false;
                i+=16;
            }
            for (;i<a.Length;i++)
                if (a[i]!=b[i]) return false;
            return true;
        }
    }
}
