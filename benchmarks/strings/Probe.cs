using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class StringProbe
{
    public sealed class Row
    {
        public string Export {get;set;}="";
        public int Length {get;set;}
        public int Kind {get;set;}
        public int Actual {get;set;}
    }
    public sealed class Report
    {
        public string Implementation {get;set;}="";
        public long Checks {get;set;}
        public string Digest {get;set;}="";
        public List<Row> Outputs {get;set;}=new List<Row>();
    }

    public static Report Run(string path,string implementation)
    {
        var handle=NativeLibrary.Load(path);
        try
        {
            var construct=Marshal.GetDelegateForFunctionPointer<Utf8Probe.Three>(NativeLibrary.GetExport(handle,"construct4"));
            var scan=Marshal.GetDelegateForFunctionPointer<Utf8Probe.Two>(NativeLibrary.GetExport(handle,"scan"));
            var equal=Marshal.GetDelegateForFunctionPointer<Utf8Probe.Two>(NativeLibrary.GetExport(handle,"equal"));
            var literal=Marshal.GetDelegateForFunctionPointer<Utf8Probe.Two>(NativeLibrary.GetExport(handle,"literal"));
            var report=new Report {Implementation=implementation};
            byte[] bytes=new byte[4];
            ulong digest=14695981039346656037UL;
            void Check(int packed,int length)
            {
                for(int i=0;i<4;i++) bytes[i]=unchecked((byte)(packed>>(8*i)));
                int count=Utf8Probe.CountOracle(bytes.AsSpan(0,length),false);
                int expected=count<0 ? count : length*8+count;
                int actual=construct(packed,length,0);
                if(actual!=expected) throw new InvalidOperationException($"{implementation} construct {packed:X8}/{length}: {actual}!={expected}");
                digest=unchecked((digest^(uint)actual)*1099511628211UL);
                report.Checks++;
            }
            for(int scalar=0;scalar<=0x10FFFF;scalar++)
            {
                if(scalar>=0xD800 && scalar<=0xDFFF) continue;
                int length=new Rune(scalar).EncodeToUtf8(bytes);
                Check(bytes[0]|bytes[1]<<8|bytes[2]<<16|bytes[3]<<24,length);
            }
            Check(0,0);
            for(int i=0;i<256;i++) Check(i,1);
            for(int i=0;i<65536;i++) Check(i,2);
            int[] leads={0x80,0xC0,0xC1,0xC2,0xDF,0xE0,0xED,0xEF,0xF0,0xF4,0xF5,0xFF};
            int[] tails={0,127,128,143,159,160,191,192,255};
            foreach(int lead in leads)
                for(int second=0;second<256;second++)
                    foreach(int third in tails)
                    {
                        Check(lead|second<<8|third<<16,3);
                        foreach(int fourth in tails) Check(lead|second<<8|third<<16|fourth<<24,4);
                    }
            uint state=0xC0FFEE;
            for(int i=0;i<100000;i++) { state=unchecked(state*1664525+1013904223); Check(unchecked((int)state),i%5); }
            report.Digest=digest.ToString("X16");
            foreach(int length in new[] {0,1,2,3,4,7,8,11,12,31,32,33,255,256,257,1024,4096,65536})
                for(int kind=0;kind<5;kind++)
                    foreach(string export in new[] {"scan","equal"})
                    {
                        int expected=export=="scan" ? Utf8Probe.CountOracle(Utf8Probe.Input(length,kind),false) : length==0 || (kind&1)==0 ? 1 : 0;
                        int actual=(export=="scan" ? scan : equal)(length,kind);
                        if(actual!=expected) throw new InvalidOperationException($"{implementation} {export} {length}/{kind}: {actual}!={expected}");
                        report.Outputs.Add(new Row {Export=export,Length=length,Kind=kind,Actual=actual});
                    }
            string[] texts={"","中","A中😀e\u0301\0","\0","é"};
            for(int kind=0;kind<texts.Length;kind++)
            {
                int expected=Encoding.UTF8.GetByteCount(texts[kind])*8;
                foreach(var unused in texts[kind].EnumerateRunes()) expected++;
                int actual=literal(kind,0);
                if(actual!=expected) throw new InvalidOperationException("literal mismatch");
                report.Outputs.Add(new Row {Export="literal",Length=kind,Kind=0,Actual=actual});
            }
            return report;
        }
        finally {NativeLibrary.Free(handle);}
    }
}
