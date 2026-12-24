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
            while (a.Length-i>=8)
            {
                var x=a.Slice(i,8);
                var y=b.Slice(i,8);
                int different=(x[0]^y[0])|(x[1]^y[1])|(x[2]^y[2])|(x[3]^y[3])
                    |(x[4]^y[4])|(x[5]^y[5])|(x[6]^y[6])|(x[7]^y[7]);
                if (different!=0) return false;
                i+=8;
            }
            for (;i<a.Length;i++)
                if (a[i]!=b[i]) return false;
            return true;
        }
    }
}
