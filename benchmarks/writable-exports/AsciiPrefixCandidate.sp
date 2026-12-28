using System;

namespace Sharpest.Text
{
    // Experimental validated transcoder (revision 6). Adoption requires timing qualification.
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
                // Each view proves that all thirty-two byte reads are inside the input.
                while(source.Length-offset>=32)
                {
                    var block=source.Slice(offset,32);
                    int bits=(block[0]|(block[1]<<8)|(block[2]<<16)|(block[3]<<24))
                        |(block[4]|(block[5]<<8)|(block[6]<<16)|(block[7]<<24))
                        |(block[8]|(block[9]<<8)|(block[10]<<16)|(block[11]<<24))
                        |(block[12]|(block[13]<<8)|(block[14]<<16)|(block[15]<<24))
                        |(block[16]|(block[17]<<8)|(block[18]<<16)|(block[19]<<24))
                        |(block[20]|(block[21]<<8)|(block[22]<<16)|(block[23]<<24))
                        |(block[24]|(block[25]<<8)|(block[26]<<16)|(block[27]<<24))
                        |(block[28]|(block[29]<<8)|(block[30]<<16)|(block[31]<<24));
                    if((bits&-2139062144)!=0) break;
                    offset+=32;
                }
                if(source.Length-offset>=16)
                {
                    var block=source.Slice(offset,16);
                    int bits=(block[0]|(block[1]<<8)|(block[2]<<16)|(block[3]<<24))
                        |(block[4]|(block[5]<<8)|(block[6]<<16)|(block[7]<<24))
                        |(block[8]|(block[9]<<8)|(block[10]<<16)|(block[11]<<24))
                        |(block[12]|(block[13]<<8)|(block[14]<<16)|(block[15]<<24));
                    if((bits&-2139062144)==0) offset+=16;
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

        public static bool TryEncodeUtf8Into(ReadOnlySpan<char> source, Span<byte> destination, out int bytesWritten, out int errorOffset)
        {
            bytesWritten=0;
            errorOffset=-1;
            if(source.Length==0) return true;
            int offset=0;
            if(source[0]<128)
            {
                // Eight UTF-16 units fit one 128-bit load; safe views bound every read.
                while(source.Length-offset>=8)
                {
                    var block=source.Slice(offset,8);
                    int bits=block[0]|block[1]|block[2]|block[3]|block[4]|block[5]|block[6]|block[7];
                    if((bits&-128)!=0) break;
                    offset+=8;
                }
                while(offset<source.Length && source[offset]<128) offset++;
            }
            else if(source[0]>=55296 && source[0]<=57343)
            {
                if(source[0]>56319 || source.Length<2)
                {
                    errorOffset=0;
                    return false;
                }
                var pair=source.Slice(0,2);
                if(pair[1]<56320 || pair[1]>57343)
                {
                    errorOffset=0;
                    return false;
                }
            }
            int ascii=offset, count=ascii;
            // Validate surrogate pairs and count bytes without decoding each scalar.
            while(offset<source.Length)
            {
                int first=source[offset];
                if(first>=55296 && first<=57343)
                {
                    if(first>56319 || source.Length-offset<2)
                    {
                        errorOffset=offset;
                        return false;
                    }
                    var pair=source.Slice(offset,2);
                    if(pair[1]<56320 || pair[1]>57343)
                    {
                        errorOffset=offset;
                        return false;
                    }
                    if(count>2147483647-4)
                    {
                        errorOffset=offset;
                        return false;
                    }
                    count+=4;
                    offset+=2;
                }
                else
                {
                    int width=first<128?1:first<2048?2:3;
                    if(count>2147483647-width)
                    {
                        errorOffset=offset;
                        return false;
                    }
                    count+=width;
                    offset++;
                }
            }
            // Invalid input wins over insufficient capacity, with no partial writes.
            if(count>destination.Length) return false;
            var prefix=source.Slice(0,ascii);
            var target=destination.Slice(0,ascii);
            for(int i=0;i<prefix.Length;i++) target[i]=(byte)prefix[i];
            offset=ascii;
            int at=ascii;
            // The synchronous borrow keeps the validated source unchanged.
            while(offset<source.Length)
            {
                int scalar=source[offset++];
                if(scalar<128) destination[at++]=(byte)scalar;
                else if(scalar<2048)
                {
                    destination[at++]=(byte)(192|(scalar>>6));
                    destination[at++]=(byte)(128|(scalar&63));
                }
                else if(scalar<55296 || scalar>57343)
                {
                    destination[at++]=(byte)(224|(scalar>>12));
                    destination[at++]=(byte)(128|((scalar>>6)&63));
                    destination[at++]=(byte)(128|(scalar&63));
                }
                else
                {
                    scalar=65536+((scalar-55296)<<10)+(source[offset++]-56320);
                    destination[at++]=(byte)(240|(scalar>>18));
                    destination[at++]=(byte)(128|((scalar>>12)&63));
                    destination[at++]=(byte)(128|((scalar>>6)&63));
                    destination[at++]=(byte)(128|(scalar&63));
                }
            }
            bytesWritten=count;
            return true;
        }
    }
}
