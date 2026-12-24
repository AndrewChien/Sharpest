using System;

namespace Sharpest.Text
{
    public static class Utf8
    {
        // Decode one scalar. Failure leaves byteOffset unchanged and scalar zero.
        public static bool TryDecodeNext(ReadOnlySpan<byte> data, ref int byteOffset, out int scalar)
        {
            scalar=0;
            int index=byteOffset;
            if (index<0 || index>=data.Length) return false;
            int lead=data[index];
            if (lead<128)
            {
                scalar=lead;
                byteOffset=index+1;
                return true;
            }

            int width=0;
            int mask=0;
            if (lead>=194 && lead<=223) { width=2; mask=31; }
            else if (lead>=224 && lead<=239) { width=3; mask=15; }
            else if (lead>=240 && lead<=244) { width=4; mask=7; }
            else return false;
            if (data.Length-index<width) return false;

            int second=data[index+1];
            if (second<128 || second>191) return false;
            if (lead==224 && second<160 || lead==237 && second>=160 ||
                lead==240 && second<144 || lead==244 && second>=144) return false;
            int value=((lead&mask)<<6) | (second&63);
            for (int i=2;i<width;i++)
            {
                int next=data[index+i];
                if (next<128 || next>191) return false;
                value=(value<<6) | (next&63);
            }
            scalar=value;
            byteOffset=index+width;
            return true;
        }

        // Strict whole-buffer validation. On failure errorOffset points to the
        // first invalid sequence, and runeCount is zero (no partial count).
        public static bool TryCountRunes(ReadOnlySpan<byte> data, out int runeCount, out int errorOffset)
        {
            runeCount=0;
            errorOffset=-1;
            int offset=0;
            int count=0;
            // Skip an ASCII prefix in blocks; sequence checks below retain
            // the exact first-error position without decoding scalar values.
            while (data.Length-offset>=16)
            {
                var block=data.Slice(offset,16);
                int bits=(block[0]|(block[1]<<8)|(block[2]<<16)|(block[3]<<24))
                    |(block[4]|(block[5]<<8)|(block[6]<<16)|(block[7]<<24))
                    |(block[8]|(block[9]<<8)|(block[10]<<16)|(block[11]<<24))
                    |(block[12]|(block[13]<<8)|(block[14]<<16)|(block[15]<<24));
                // Signed 0x80808080 tests every byte's high bit after packing.
                if ((bits&-2139062144)!=0) break;
                offset+=16;
                count+=16;
            }
            while (offset<data.Length && data[offset]<128)
            {
                offset++;
                count++;
            }
            while (offset<data.Length)
            {
                int lead=data[offset];
                if (lead<128) offset++;
                else if (lead<224)
                {
                    if (lead<194 || data.Length-offset<2) break;
                    var sequence=data.Slice(offset,2);
                    if ((sequence[1]&192)!=128) break;
                    offset+=2;
                }
                else if (lead<240)
                {
                    if (data.Length-offset<3) break;
                    var sequence=data.Slice(offset,3);
                    int second=sequence[1];
                    if ((second&192)!=128 || (sequence[2]&192)!=128 ||
                        lead==224 && second<160 || lead==237 && second>=160) break;
                    offset+=3;
                }
                else
                {
                    if (lead>244 || data.Length-offset<4) break;
                    var sequence=data.Slice(offset,4);
                    int second=sequence[1];
                    if ((second&192)!=128 || (sequence[2]&192)!=128 || (sequence[3]&192)!=128 ||
                        lead==240 && second<144 || lead==244 && second>=144) break;
                    offset+=4;
                }
                count++;
            }
            if (offset<data.Length)
            {
                errorOffset=offset;
                return false;
            }
            runeCount=count;
            return true;
        }
    }
}
