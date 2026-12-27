using System;

namespace Sharpest.Text
{
    // Experimental caller-buffer decoder. Adoption requires separate timing qualification.
    public static class UtfTranscoderAsciiCandidate
    {
        public static bool TryDecodeUtf8Into(ReadOnlySpan<byte> source, Span<char> destination, out int charsWritten, out int errorOffset)
        {
            charsWritten=0;
            errorOffset=-1;
            if(source.Length==0) return true;
            int offset=0, scalar;
            // Each view proves that all sixteen byte reads are inside the input.
            while(source.Length-offset>=16)
            {
                var block=source.Slice(offset,16);
                int bits=(block[0]|(block[1]<<8)|(block[2]<<16)|(block[3]<<24))
                    |(block[4]|(block[5]<<8)|(block[6]<<16)|(block[7]<<24))
                    |(block[8]|(block[9]<<8)|(block[10]<<16)|(block[11]<<24))
                    |(block[12]|(block[13]<<8)|(block[14]<<16)|(block[15]<<24));
                if((bits&-2139062144)!=0) break;
                offset+=16;
            }
            while(offset<source.Length && source[offset]<128) offset++;
            int ascii=offset, count=ascii;
            while(offset<source.Length)
            {
                int start=offset;
                if(!Sharpest.Text.Utf8.TryDecodeNext(source,ref offset,out scalar))
                {
                    errorOffset=start;
                    return false;
                }
                count+=scalar<=65535?1:2;
            }
            // Validate the entire input before checking capacity or writing any prefix.
            if(count>destination.Length) return false;
            var prefix=source.Slice(0,ascii);
            var target=destination.Slice(0,ascii);
            for(int i=0;i<prefix.Length;i++) target[i]=(char)prefix[i];
            offset=ascii;
            int at=ascii;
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
    }
}
