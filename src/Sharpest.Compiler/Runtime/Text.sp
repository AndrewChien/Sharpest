using System;

namespace Sharpest.CompilerRuntime.Text
{
    public static class Operations
    {
        public static int CountRunes(in string text)
        {
            var bytes=text.AsBytes();
            int count=0;
            for (int i=0;i<bytes.Length;i++)
                if ((bytes[i]&192)!=128) count++;
            return count;
        }

        // Deterministic UTF-8 byte hash for structural record equality; not a keyed map hash.
        public static int Hash(in string text)
        {
            var bytes = text.AsBytes();
            int hash = -2128831035;
            for (int i = 0; i < bytes.Length; i++) hash = unchecked((hash ^ bytes[i]) * 16777619);
            return hash;
        }

        public static bool Equal(in string left, in string right)
        {
            if (left.ByteLength!=right.ByteLength) return false;
            var a=left.AsBytes();
            var b=right.AsBytes();
            int i=0;
            while (a.Length-i>=64)
            {
                var x=a.Slice(i,64);
                var y=b.Slice(i,64);
                int different0=(x[0]^y[0])|(x[1]^y[1])|(x[2]^y[2])|(x[3]^y[3])
                    |(x[4]^y[4])|(x[5]^y[5])|(x[6]^y[6])|(x[7]^y[7])
                    |(x[8]^y[8])|(x[9]^y[9])|(x[10]^y[10])|(x[11]^y[11])
                    |(x[12]^y[12])|(x[13]^y[13])|(x[14]^y[14])|(x[15]^y[15]);
                int different1=(x[16]^y[16])|(x[17]^y[17])|(x[18]^y[18])|(x[19]^y[19])
                    |(x[20]^y[20])|(x[21]^y[21])|(x[22]^y[22])|(x[23]^y[23])
                    |(x[24]^y[24])|(x[25]^y[25])|(x[26]^y[26])|(x[27]^y[27])
                    |(x[28]^y[28])|(x[29]^y[29])|(x[30]^y[30])|(x[31]^y[31]);
                int different2=(x[32]^y[32])|(x[33]^y[33])|(x[34]^y[34])|(x[35]^y[35])
                    |(x[36]^y[36])|(x[37]^y[37])|(x[38]^y[38])|(x[39]^y[39])
                    |(x[40]^y[40])|(x[41]^y[41])|(x[42]^y[42])|(x[43]^y[43])
                    |(x[44]^y[44])|(x[45]^y[45])|(x[46]^y[46])|(x[47]^y[47]);
                int different3=(x[48]^y[48])|(x[49]^y[49])|(x[50]^y[50])|(x[51]^y[51])
                    |(x[52]^y[52])|(x[53]^y[53])|(x[54]^y[54])|(x[55]^y[55])
                    |(x[56]^y[56])|(x[57]^y[57])|(x[58]^y[58])|(x[59]^y[59])
                    |(x[60]^y[60])|(x[61]^y[61])|(x[62]^y[62])|(x[63]^y[63]);
                if ((different0|different1|different2|different3)!=0) return false;
                i+=64;
            }
            while (a.Length-i>=16)
            {
                var x=a.Slice(i,16);
                var y=b.Slice(i,16);
                int different=(x[0]^y[0])|(x[1]^y[1])|(x[2]^y[2])|(x[3]^y[3])
                    |(x[4]^y[4])|(x[5]^y[5])|(x[6]^y[6])|(x[7]^y[7])
                    |(x[8]^y[8])|(x[9]^y[9])|(x[10]^y[10])|(x[11]^y[11])
                    |(x[12]^y[12])|(x[13]^y[13])|(x[14]^y[14])|(x[15]^y[15]);
                if (different!=0) return false;
                i+=16;
            }
            for (;i<a.Length;i++)
                if (a[i]!=b[i]) return false;
            return true;
        }
    }
}
