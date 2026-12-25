using System;
using Sharpest.Text;

namespace Sharpest.Utf16Int32
{
    public static class Kernels
    {
        public static int Parse(ReadOnlySpan<char> input, out int value) => Utf16Parser.TryParseInt32(input,out value) ? 1 : 0;

        // Heap control is separate from the parser and is never used for timing.
        public static int Buffer(int length,int kind)
        {
            if (length<0) return -2;
            char[] input=new char[length];
            for (int i=0;i<length;i++) input[i]='0';
            if (length>0)
            {
                if (kind==1) input[length-1]='7';
                if (kind==2) input[length-1]=(char)0xd800;
                if (kind==3) input[0]='-';
            }
            int value=123;
            return Utf16Parser.TryParseInt32(input,out value) ? value : -1;
        }
    }
}
