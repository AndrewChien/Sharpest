using System;
using Sharpest.Text;

static class Program
{
    static int Main()
    {
        byte[] input={0,65,228,184,173,240,159,152,128,239,187,191};
        char[] units;
        byte[] output;
        int error;
        if(!UtfTranscoder.TryDecodeUtf8(input,out units,out error)||error!=-1) return 1;
        var text=Utf16String.FromArray(units);
        if(text.Length!=6||text[0]!=0||text[2]!='中'||text[3]!=(char)55357||text[4]!=(char)56832||text[5]!=(char)65279) return 2;
        if(!UtfTranscoder.TryEncodeUtf8(text.AsSpan(),out output,out error)||error!=-1) return 3;
        if(!output.AsSpan().SequenceEqual(input)) return 4;
        if(UtfTranscoder.TryEncodeUtf8(new char[]{'a',(char)55296},out output,out error)||output.Length!=0||error!=1) return 5;
        return 0;
    }
}
