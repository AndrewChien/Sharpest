using System;

public static class Api
{
    public static int Decode(ReadOnlySpan<byte> input, ReadOnlySpan<char> expected, int capacity, int expectedError)
    {
        if(capacity<0||capacity>65536) return 90;
        Span<char> output=stackalloc char[capacity+2];
        output.Fill((char)42330);
        int written, error;
        bool valid=Sharpest.Text.UtfTranscoder.TryDecodeUtf8Into(input,output.Slice(1,capacity),out written,out error);
        bool success=expectedError<0&&capacity>=expected.Length;
        if(valid!=success||error!=expectedError||written!=(success?expected.Length:0)) return 1;
        for(int i=0;i<output.Length;i++)
            if(output[i]!=(success&&i>0&&i<=expected.Length?expected[i-1]:(char)42330)) return 2;
        return 0;
    }
    public static int Encode(ReadOnlySpan<char> input, ReadOnlySpan<byte> expected, int capacity, int expectedError)
    {
        if(capacity<0||capacity>65536) return 90;
        Span<byte> output=stackalloc byte[capacity+2];
        output.Fill((byte)165);
        int written, error;
        bool valid=Sharpest.Text.UtfTranscoder.TryEncodeUtf8Into(input,output.Slice(1,capacity),out written,out error);
        bool success=expectedError<0&&capacity>=expected.Length;
        if(valid!=success||error!=expectedError||written!=(success?expected.Length:0)) return 1;
        for(int i=0;i<output.Length;i++)
            if(output[i]!=(success&&i>0&&i<=expected.Length?expected[i-1]:(byte)165)) return 2;
        return 0;
    }
    public static int OwnedDecode(ReadOnlySpan<byte> input, ReadOnlySpan<char> expected, int capacity, int expectedError)
    {
        char[] result;int error;
        bool valid=Sharpest.Text.UtfTranscoder.TryDecodeUtf8(input,out result,out error);
        if(valid!=(expectedError<0)||error!=expectedError||result.Length!=expected.Length) return 1;
        for(int i=0;i<result.Length;i++) if(result[i]!=expected[i]) return 2;
        return 0;
    }
    public static int OwnedEncode(ReadOnlySpan<char> input, ReadOnlySpan<byte> expected, int capacity, int expectedError)
    {
        byte[] result;int error;
        bool valid=Sharpest.Text.UtfTranscoder.TryEncodeUtf8(input,out result,out error);
        if(valid!=(expectedError<0)||error!=expectedError||result.Length!=expected.Length) return 1;
        for(int i=0;i<result.Length;i++) if(result[i]!=expected[i]) return 2;
        return 0;
    }
}
