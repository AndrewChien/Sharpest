using System;

public static class Api
{
    public static int Decode(ReadOnlySpan<byte> input, ReadOnlySpan<char> expected, int expectedError)
    {
        char[] result;
        int error;
        bool valid=Sharpest.Text.UtfTranscoder.TryDecodeUtf8(input,out result,out error);
        if(valid!=(expectedError<0)||error!=expectedError||result.Length!=expected.Length) return 1;
        for(int i=0;i<result.Length;i++) if(result[i]!=expected[i]) return 2;
        return 0;
    }
    public static int Encode(ReadOnlySpan<char> input, ReadOnlySpan<byte> expected, int expectedError)
    {
        byte[] result;
        int error;
        bool valid=Sharpest.Text.UtfTranscoder.TryEncodeUtf8(input,out result,out error);
        if(valid!=(expectedError<0)||error!=expectedError||result.Length!=expected.Length) return 1;
        for(int i=0;i<result.Length;i++) if(result[i]!=expected[i]) return 2;
        return 0;
    }
}
