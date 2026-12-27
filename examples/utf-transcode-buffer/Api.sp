using System;

namespace Sharpest.Text.Native;

public static class Api
{
    public static int Decode(ReadOnlySpan<byte> source,Span<char> destination,out int written,out int errorOffset)
        =>Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(source,destination,out written,out errorOffset)?1:0;

    public static int Encode(ReadOnlySpan<char> source,Span<byte> destination,out int written,out int errorOffset)
        =>Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(source,destination,out written,out errorOffset)?1:0;
}
