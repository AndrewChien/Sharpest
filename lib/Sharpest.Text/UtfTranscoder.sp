using System;

namespace Sharpest.Text;

// Strict Unicode conversion. Failure exposes no partial output.
public static class UtfTranscoder
{
    public static bool TryDecodeUtf8(ReadOnlySpan<byte> source, out char[] text, out int errorOffset)
    {
        text=new char[0];
        errorOffset=-1;
        int offset=0, count=0, scalar;
        while(offset<source.Length)
        {
            int start=offset;
            if(!Sharpest.Text.Utf8.TryDecodeNext(source,ref offset,out scalar))
            {
                errorOffset=start;
                return false;
            }
            // UTF-16 output units cannot outnumber the UTF-8 input bytes.
            count+=scalar<=65535?1:2;
        }
        char[] result=new char[count];
        offset=0;
        int at=0;
        while(offset<source.Length)
        {
            Sharpest.Text.Utf8.TryDecodeNext(source,ref offset,out scalar);
            if(scalar<=65535) result[at++]=(char)scalar;
            else
            {
                int value=scalar-65536;
                result[at++]=(char)(55296+(value>>10));
                result[at++]=(char)(56320+(value&1023));
            }
        }
        text=result;
        return true;
    }

    public static bool TryEncodeUtf8(ReadOnlySpan<char> source, out byte[] bytes, out int errorOffset)
    {
        bytes=new byte[0];
        errorOffset=-1;
        int offset=0, count=0, scalar;
        while(offset<source.Length)
        {
            int start=offset;
            if(!TryDecodeUtf16(source,ref offset,out scalar))
            {
                errorOffset=start;
                return false;
            }
            int width=scalar<128?1:scalar<2048?2:scalar<65536?3:4;
            if(count>2147483647-width)
            {
                errorOffset=start;
                return false;
            }
            count+=width;
        }
        byte[] result=new byte[count];
        offset=0;
        int at=0;
        while(offset<source.Length)
        {
            TryDecodeUtf16(source,ref offset,out scalar);
            if(scalar<128) result[at++]=(byte)scalar;
            else if(scalar<2048)
            {
                result[at++]=(byte)(192|(scalar>>6));
                result[at++]=(byte)(128|(scalar&63));
            }
            else if(scalar<65536)
            {
                result[at++]=(byte)(224|(scalar>>12));
                result[at++]=(byte)(128|((scalar>>6)&63));
                result[at++]=(byte)(128|(scalar&63));
            }
            else
            {
                result[at++]=(byte)(240|(scalar>>18));
                result[at++]=(byte)(128|((scalar>>12)&63));
                result[at++]=(byte)(128|((scalar>>6)&63));
                result[at++]=(byte)(128|(scalar&63));
            }
        }
        bytes=result;
        return true;
    }

    public static bool TryDecodeUtf8Into(ReadOnlySpan<byte> source, Span<char> destination, out int charsWritten, out int errorOffset)
    {
        charsWritten=0;
        errorOffset=-1;
        int offset=0, count=0, scalar;
        while(offset<source.Length)
        {
            int start=offset;
            if(!Sharpest.Text.Utf8.TryDecodeNext(source,ref offset,out scalar))
            {
                errorOffset=start;
                return false;
            }
            // UTF-16 output units cannot outnumber the UTF-8 input bytes.
            count+=scalar<=65535?1:2;
        }
        if(count>destination.Length) return false;
        offset=0;
        int at=0;
        while(offset<source.Length)
        {
            Sharpest.Text.Utf8.TryDecodeNext(source,ref offset,out scalar);
            if(scalar<=65535) destination[at++]=(char)scalar;
            else
            {
                int value=scalar-65536;
                destination[at++]=(char)(55296+(value>>10));
                destination[at++]=(char)(56320+(value&1023));
            }
        }
        charsWritten=count;
        return true;
    }

    public static bool TryEncodeUtf8Into(ReadOnlySpan<char> source, Span<byte> destination, out int bytesWritten, out int errorOffset)
    {
        bytesWritten=0;
        errorOffset=-1;
        int offset=0, count=0, scalar;
        while(offset<source.Length)
        {
            int start=offset;
            if(!TryDecodeUtf16(source,ref offset,out scalar))
            {
                errorOffset=start;
                return false;
            }
            int width=scalar<128?1:scalar<2048?2:scalar<65536?3:4;
            if(count>2147483647-width)
            {
                errorOffset=start;
                return false;
            }
            count+=width;
        }
        if(count>destination.Length) return false;
        offset=0;
        int at=0;
        while(offset<source.Length)
        {
            TryDecodeUtf16(source,ref offset,out scalar);
            if(scalar<128) destination[at++]=(byte)scalar;
            else if(scalar<2048)
            {
                destination[at++]=(byte)(192|(scalar>>6));
                destination[at++]=(byte)(128|(scalar&63));
            }
            else if(scalar<65536)
            {
                destination[at++]=(byte)(224|(scalar>>12));
                destination[at++]=(byte)(128|((scalar>>6)&63));
                destination[at++]=(byte)(128|(scalar&63));
            }
            else
            {
                destination[at++]=(byte)(240|(scalar>>18));
                destination[at++]=(byte)(128|((scalar>>12)&63));
                destination[at++]=(byte)(128|((scalar>>6)&63));
                destination[at++]=(byte)(128|(scalar&63));
            }
        }
        bytesWritten=count;
        return true;
    }

    private static bool TryDecodeUtf16(ReadOnlySpan<char> source, ref int offset, out int scalar)
    {
        scalar=0;
        int first=source[offset];
        if(first<55296||first>57343)
        {
            scalar=first;
            offset++;
            return true;
        }
        if(first>56319||source.Length-offset<2) return false;
        int second=source[offset+1];
        if(second<56320||second>57343) return false;
        scalar=65536+((first-55296)<<10)+(second-56320);
        offset+=2;
        return true;
    }
}
