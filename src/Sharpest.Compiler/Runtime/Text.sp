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
            for (int i=0;i<a.Length;i++)
                if (a[i]!=b[i]) return false;
            return true;
        }
    }
}
