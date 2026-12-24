using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class StringConcatProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int count,int kind);
    public sealed class Row
    {
        public string Export {get;set;}="";
        public int Count {get;set;}
        public int Kind {get;set;}
        public int Actual {get;set;}
    }
    public sealed class Report
    {
        public string Implementation {get;set;}="";
        public List<Row> Outputs {get;set;}=new List<Row>();
    }

    public static Report Run(string path,string implementation)
    {
        var handle=NativeLibrary.Load(path);
        try
        {
            var lengths=new List<int>();
            for(int i=0;i<130;i++) lengths.Add(i);
            lengths.AddRange(new[] {191,192,193,255,256,257,511,512,513,1024,4096});
            var report=new Report {Implementation=implementation};
            foreach(string export in new[] {"concat","self_concat","empty","chain"})
            {
                var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,export));
                foreach(int count in lengths)
                    for(int kind=0;kind<4;kind++)
                    {
                        int actual=kernel(count,kind),expected=Oracle(export,count,kind);
                        if(actual!=expected) throw new InvalidOperationException(implementation+" "+export+" "+count+"/"+kind+": "+actual+" != "+expected);
                        report.Outputs.Add(new Row {Export=export,Count=count,Kind=kind,Actual=actual});
                    }
            }
            return report;
        }
        finally {NativeLibrary.Free(handle);}
    }

    public static int Oracle(string export,int count,int kind)
    {
        // Build Unicode scalar strings, then encode with BCL; native inputs are raw bytes.
        string a=Text(count,kind),b="",result;
        switch(export)
        {
            case "concat": b=Text(count/2,kind+1); result=a+b; break;
            case "self_concat": b=a; result=a+a; break;
            case "empty": result=a; break;
            case "chain": result="A"+a+"\0中"; break;
            default: throw new ArgumentException(export);
        }
        int hash=17;
        foreach(string text in new[] {result,a,b})
        {
            byte[] bytes=Encoding.UTF8.GetBytes(text);
            hash=unchecked(hash*16777619)^bytes.Length;
            foreach(byte value in bytes) hash=unchecked(hash*16777619)^value;
        }
        return hash&2147483647;
    }

    private static string Text(int count,int kind)
    {
        var text=new StringBuilder();
        for(int i=0;i<count;i++)
            if((kind&1)!=0) text.Append(char.ConvertFromUtf32(0x10000+((i+kind*13)&4095)));
            else text.Append((char)((i*73+kind*19)&127));
        return text.ToString();
    }
}
