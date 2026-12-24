using System;

static class Program
{
    static int Main()
    {
        // NUL, A, é, 中, 😀, e + combining acute, BOM, U+FFFF.
        byte[] bytes={0,65,195,169,228,184,173,240,159,152,128,101,204,129,239,187,191,239,191,191};
        ReadOnlySpan<byte> data=bytes;
        int count,error;
        if (!Sharpest.Text.Utf8.TryCountRunes(data,out count,out error) || count!=9 || error!=-1) return 1;
        int offset=7,scalar;
        if (!Sharpest.Text.Utf8.TryDecodeNext(data,ref offset,out scalar) || scalar!=128512 || offset!=11) return 2;
        var truncated=data.Slice(0,10);
        if (Sharpest.Text.Utf8.TryCountRunes(truncated,out count,out error) || count!=0 || error!=7) return 3;
        return 0;
    }
}
