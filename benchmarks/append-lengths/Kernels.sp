public static class LengthKernels
{
    static string Make(int length)
    {
        byte[] bytes=new byte[length];
        for(int i=0;i<length;i++) bytes[i]=(byte)(i%90+32);
        return string.FromUtf8(bytes).Unwrap();
    }

    public static int Run(int count,int length)
    {
        string suffix=Make(length),text=default;
        for(int i=0;i<count;i++) text+=suffix;
        int hash=17;
        foreach(byte b in text.AsBytes()) hash=(hash*16777619)^b;
        return (hash^text.ByteLength)&2147483647;
    }
}
