using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class Utf8Probe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Three(int packed, int length, int offset);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Two(int length, int kind);

    public sealed class ScanOutput
    {
        public string Export { get; set; } = "";
        public int Length { get; set; }
        public int Kind { get; set; }
        public int Expected { get; set; }
        public int Actual { get; set; }
        public int? Utf16CodeUnits { get; set; }
    }

    public sealed class Report
    {
        public string Implementation { get; set; } = "";
        public long ValidScalars { get; set; }
        public long ShortInputs { get; set; }
        public long BoundaryInputs { get; set; }
        public long RandomInputs { get; set; }
        public long DecodeChecks { get; set; }
        public long CountChecks { get; set; }
        public string Digest { get; set; } = "";
        public List<ScanOutput> Outputs { get; set; } = new List<ScanOutput>();
    }

    public static Report Run(string path, string implementation)
    {
        IntPtr handle=NativeLibrary.Load(path);
        try
        {
            return Validate(
                Marshal.GetDelegateForFunctionPointer<Three>(NativeLibrary.GetExport(handle,"decode4")),
                Marshal.GetDelegateForFunctionPointer<Three>(NativeLibrary.GetExport(handle,"count4")),
                Marshal.GetDelegateForFunctionPointer<Two>(NativeLibrary.GetExport(handle,"scan")),
                Marshal.GetDelegateForFunctionPointer<Two>(NativeLibrary.GetExport(handle,"sum")),implementation);
        }
        finally { NativeLibrary.Free(handle); }
    }

    public static int DecodeOracle(ReadOnlySpan<byte> data, int offset)
    {
        if (offset<0 || offset>=data.Length) return -1;
        Rune scalar; int consumed;
        return Rune.DecodeFromUtf8(data.Slice(offset),out scalar,out consumed)==OperationStatus.Done
            ? scalar.Value | (consumed<<21) : -1;
    }

    public static int CountOracle(ReadOnlySpan<byte> data, bool sum)
    {
        int offset=0,value=0;
        while (offset<data.Length)
        {
            Rune scalar; int consumed;
            if (Rune.DecodeFromUtf8(data.Slice(offset),out scalar,out consumed)!=OperationStatus.Done) return ~offset;
            offset+=consumed;
            value=sum ? (value+scalar.Value)&65535 : value+1;
        }
        return value;
    }

    public static byte[] Input(int length, int kind)
    {
        byte[] data=new byte[length];
        byte[] chinese=Encoding.UTF8.GetBytes("中");
        byte[] mixed=Encoding.UTF8.GetBytes("A中😀e\u0301\0");
        for (int i=0;i<length;i++)
            data[i]=kind==0 || kind==3 ? (byte)(65+(i&15))
                : kind==1 ? chinese[i%chinese.Length]
                : kind==2 ? mixed[i%mixed.Length] : unchecked((byte)(i*73+19));
        if (kind==3 && length>0) data[length-1]=255;
        return data;
    }

    public static Report Validate(Three decode, Three count, Two scan, Two sum, string implementation)
    {
        Report report=new Report { Implementation=implementation };
        byte[] buffer=new byte[4];
        ulong digest=14695981039346656037UL;
        void Check(int packed, int length, int offset, bool knownScalar=false, int scalar=0)
        {
            for (int i=0;i<4;i++) buffer[i]=unchecked((byte)(packed>>(i*8)));
            var input=buffer.AsSpan(0,length);
            int expected=knownScalar ? scalar | (length<<21) : DecodeOracle(input,offset);
            int actual=decode(packed,length,offset);
            if (actual!=expected) throw new InvalidOperationException($"{implementation} decode {packed:X8}/{length}@{offset}: {actual}!={expected}");
            report.DecodeChecks++;
            digest=unchecked((digest^(uint)actual)*1099511628211UL);
            expected=knownScalar ? 1 : CountOracle(input,false);
            actual=count(packed,length,0);
            if (actual!=expected) throw new InvalidOperationException($"{implementation} count {packed:X8}/{length}: {actual}!={expected}");
            report.CountChecks++;
            digest=unchecked((digest^(uint)actual)*1099511628211UL);
        }
        // The independent BCL encoder supplies every legal scalar encoding.
        for (int scalar=0;scalar<=0x10FFFF;scalar++)
        {
            if (scalar>=0xD800 && scalar<=0xDFFF) continue;
            int length=new Rune(scalar).EncodeToUtf8(buffer);
            int packed=buffer[0] | buffer[1]<<8 | buffer[2]<<16 | buffer[3]<<24;
            Check(packed,length,0,true,scalar);
            report.ValidScalars++;
        }
        Check(0,0,0); report.ShortInputs++;
        for (int value=0;value<256;value++) { Check(value,1,0); report.ShortInputs++; }
        for (int value=0;value<65536;value++) { Check(value,2,0); report.ShortInputs++; }
        int[] leads={0x80,0xC0,0xC1,0xC2,0xDF,0xE0,0xED,0xEF,0xF0,0xF4,0xF5,0xFF};
        int[] tails={0,127,128,143,159,160,191,192,255};
        foreach (int lead in leads)
            for (int second=0;second<256;second++)
                foreach (int third in tails)
                {
                    Check(lead | second<<8 | third<<16,3,0); report.BoundaryInputs++;
                    foreach (int fourth in tails)
                    {
                        Check(lead | second<<8 | third<<16 | fourth<<24,4,0); report.BoundaryInputs++;
                    }
                }
        uint state=0x8E227F13;
        int[] offsets={-1,0,1,2,3,4,int.MinValue,int.MaxValue};
        for (int i=0;i<100000;i++)
        {
            state=unchecked(state*1664525+1013904223);
            Check(unchecked((int)state),i%5,offsets[i%offsets.Length]);
            report.RandomInputs++;
        }
        int[] lengths={-1,0,1,2,3,4,7,8,11,12,13,31,32,33,257,65535,65536,65538};
        for (int kind=0;kind<5;kind++)
            foreach (int length in lengths)
            {
                byte[] data=Input(Math.Max(0,length),kind);
                foreach (bool isSum in new[] {false,true})
                {
                    int expected=length<0 ? -1 : CountOracle(data,isSum);
                    int actual=(isSum ? sum : scan)(length,kind);
                    if (actual!=expected) throw new InvalidOperationException($"{implementation} {(isSum ? "sum" : "scan")}({length},{kind}): {actual}!={expected}");
                    int? units=null;
                    if (length>=0 && CountOracle(data,false)>=0) units=new UTF8Encoding(false,true).GetCharCount(data);
                    report.Outputs.Add(new ScanOutput { Export=isSum ? "sum" : "scan",Length=length,Kind=kind,Expected=expected,Actual=actual,Utf16CodeUnits=units });
                    digest=unchecked((digest^(uint)actual)*1099511628211UL);
                }
            }
        report.Digest=digest.ToString("X16");
        return report;
    }
}
