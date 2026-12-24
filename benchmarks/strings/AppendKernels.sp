using System;

namespace Sharpest.StringBench
{
    public static class AppendKernels
    {
        static string Piece(int kind) => kind==0 ? "A" : kind==1 ? "中" : kind==2 ? "😀" : "e\u0301\0";

        static string DynamicPiece(int kind)
        {
            string text=Piece(kind);
            byte[] bytes=new byte[text.ByteLength];
            var view=text.AsBytes();
            for(int i=0;i<bytes.Length;i++) bytes[i]=view[i];
            return string.FromUtf8(bytes).Unwrap();
        }

        static int Hash(in string text)
        {
            int hash=17;
            foreach(byte b in text.AsBytes()) hash=(hash*16777619)^b;
            return (hash^text.ByteLength)&2147483647;
        }

        public static int Append(int count,int kind)
        {
            string text=default,suffix=Piece(kind);
            for(int i=0;i<count;i++) text+=suffix;
            return Hash(text);
        }

        public static int ConcatLoop(int count,int kind)
        {
            string text=default,suffix=Piece(kind);
            for(int i=0;i<count;i++) text=text+suffix;
            return Hash(text);
        }

        public static int SelfAppend(int count,int kind)
        {
            string text=DynamicPiece(kind);
            for(int i=0;i<count;i++) text+=text;
            return Hash(text);
        }

        public static int DynamicAppend(int count,int kind)
        {
            string text=DynamicPiece(kind),suffix=Piece(kind);
            for(int i=0;i<count;i++) text+=suffix;
            return Hash(text);
        }
    }
}
