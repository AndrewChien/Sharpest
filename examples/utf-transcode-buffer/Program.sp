using System;
using Sharpest.Text;

static class Program
{
    static int Main()
    {
        Span<byte> input=stackalloc byte[]{0,65,228,184,173,240,159,152,128,239,187,191};
        Span<char> text=stackalloc char[8];
        Span<byte> output=stackalloc byte[14];
        int written,error;
        for(int repeat=0;repeat<3;repeat++)
        {
            text.Fill('x');output.Fill((byte)7);
            if(!UtfTranscoder.TryDecodeUtf8Into(input,text.Slice(1,6),out written,out error)||written!=6||error!=-1) return 1;
            if(text[0]!='x'||text[7]!='x'||text[1]!=0||text[3]!='中'||text[6]!=(char)65279) return 2;
            if(!UtfTranscoder.TryEncodeUtf8Into(text.Slice(1,written),output.Slice(1,12),out written,out error)||written!=12||error!=-1) return 3;
            if(!output.Slice(1,written).SequenceEqual(input)||output[0]!=7||output[13]!=7) return 4;
        }
        text.Fill('x');
        if(UtfTranscoder.TryDecodeUtf8Into(input,text.Slice(1,5),out written,out error)||written!=0||error!=-1) return 5;
        for(int i=0;i<text.Length;i++) if(text[i]!='x') return 6;
        Span<byte> invalid=stackalloc byte[]{65,255};
        if(UtfTranscoder.TryDecodeUtf8Into(invalid,Span<char>.Empty,out written,out error)||written!=0||error!=1) return 7;
        if(!UtfTranscoder.TryEncodeUtf8Into(ReadOnlySpan<char>.Empty,Span<byte>.Empty,out written,out error)||written!=0||error!=-1) return 8;
        return 0;
    }
}
