using System;

namespace Sharpest.StringBench
{
    public static class ConcatKernels
    {
        static string Make(int count,int kind)
        {
            bool unicode=(kind&1)!=0;
            byte[] bytes=new byte[count*(unicode ? 4 : 1)];
            for(int i=0;i<count;i++)
            {
                if(unicode)
                {
                    int value=(i+kind*13)&4095;
                    bytes[i*4]=240;
                    bytes[i*4+1]=144;
                    bytes[i*4+2]=(byte)(128+(value>>6));
                    bytes[i*4+3]=(byte)(128+(value&63));
                }
                else bytes[i]=(byte)((i*73+kind*19)&127);
            }
            return string.FromUtf8(bytes).Unwrap();
        }

        static int Hash(in string text,int hash)
        {
            hash=(hash*16777619)^text.ByteLength;
            foreach(byte b in text.AsBytes()) hash=(hash*16777619)^b;
            return hash;
        }

        static int Observe(in string text,in string a,in string b) => Hash(b,Hash(a,Hash(text,17)))&2147483647;

        public static int Concat(int count,int kind)
        {
            string a=Make(count,kind),b=Make(count/2,kind+1);
            string result=a+b;
            return Observe(result,a,b);
        }

        public static int Self(int count,int kind)
        {
            string a=Make(count,kind);
            string result=a+a;
            return Observe(result,a,a);
        }

        public static int Empty(int count,int kind)
        {
            string a=Make(count,kind);
            string result=(kind&2)==0 ? default(string)+a : a+"";
            return Observe(result,a,"");
        }

        public static int Chain(int count,int kind)
        {
            string a=Make(count,kind);
            string result="A"+a+"\0中";
            return Observe(result,a,"");
        }
    }
}
