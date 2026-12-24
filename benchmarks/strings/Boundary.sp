using System;

namespace Sharpest.StringBench
{
    public static class Boundary
    {
        public static int Prefix(int prefix,int packed,int width,int suffix,int padding)
        {
            int length=prefix+width+suffix;
            byte[] bytes=new byte[padding+length+16];
            for(int i=0;i<bytes.Length;i++) bytes[i]=(byte)(128+(i&63));
            for(int i=0;i<length;i++) bytes[padding+i]=(byte)(65+(i&15));
            for(int i=0;i<width;i++) bytes[padding+prefix+i]=(byte)(packed>>(8*i));
            var view=bytes.AsSpan().Slice(padding,length);
            int count,error;
            return Sharpest.Text.Utf8.TryCountRunes(view,out count,out error) ? count : ~error;
        }
    }
}
