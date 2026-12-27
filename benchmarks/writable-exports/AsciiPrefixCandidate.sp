using System;

namespace Sharpest.Text
{
    // Experimental validated decoder (revision 2). Adoption requires timing qualification.
    public static class UtfTranscoderAsciiCandidate
    {
        public static bool TryDecodeUtf8Into(ReadOnlySpan<byte> source, Span<char> destination, out int charsWritten, out int errorOffset)
        {
            charsWritten=0;
            errorOffset=-1;
            if(source.Length==0) return true;
            int offset=0;
            if(source[0]<128)
            {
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
            }
            else if(source[0]<194 || source[0]>244)
            {
                errorOffset=0;
                return false;
            }
            int ascii=offset, count=ascii;
            // Count UTF-16 units from validated sequence widths, without computing scalars.
            while(offset<source.Length)
            {
                int lead=source[offset];
                if(lead<128) offset++;
                else if(lead<224)
                {
                    if(lead<194 || source.Length-offset<2) break;
                    var sequence=source.Slice(offset,2);
                    if((sequence[1]&192)!=128) break;
                    offset+=2;
                }
                else if(lead<240)
                {
                    if(source.Length-offset<3) break;
                    var sequence=source.Slice(offset,3);
                    int second=sequence[1];
                    if((second&192)!=128 || (sequence[2]&192)!=128 ||
                        lead==224 && second<160 || lead==237 && second>=160) break;
                    offset+=3;
                }
                else
                {
                    if(lead>244 || source.Length-offset<4) break;
                    var sequence=source.Slice(offset,4);
                    int second=sequence[1];
                    if((second&192)!=128 || (sequence[2]&192)!=128 || (sequence[3]&192)!=128 ||
                        lead==240 && second<144 || lead==244 && second>=144) break;
                    offset+=4;
                    count++;
                }
                count++;
            }
            if(offset<source.Length)
            {
                errorOffset=offset;
                return false;
            }
            // Validate the entire input before checking capacity or writing any prefix.
            if(count>destination.Length) return false;
            var prefix=source.Slice(0,ascii);
            var target=destination.Slice(0,ascii);
            for(int i=0;i<prefix.Length;i++) target[i]=(char)prefix[i];
            offset=ascii;
            int at=ascii;
            // Input is unchanged during this synchronous borrow. Safe slices and stores
            // retain bounds checks; only the duplicate Unicode validation is omitted.
            while(offset<source.Length)
            {
                int lead=source[offset];
                if(lead<128)
                {
                    destination[at++]=(char)lead;
                    offset++;
                }
                else if(lead<224)
                {
                    var sequence=source.Slice(offset,2);
                    destination[at++]=(char)(((lead&31)<<6)|(sequence[1]&63));
                    offset+=2;
                }
                else if(lead<240)
                {
                    var sequence=source.Slice(offset,3);
                    destination[at++]=(char)(((lead&15)<<12)|((sequence[1]&63)<<6)|(sequence[2]&63));
                    offset+=3;
                }
                else
                {
                    var sequence=source.Slice(offset,4);
                    int value=(((lead&7)<<18)|((sequence[1]&63)<<12)|((sequence[2]&63)<<6)|(sequence[3]&63))-65536;
                    destination[at++]=(char)(55296+(value>>10));
                    destination[at++]=(char)(56320+(value&1023));
                    offset+=4;
                }
            }
            charsWritten=count;
            return true;
        }
    }
}
