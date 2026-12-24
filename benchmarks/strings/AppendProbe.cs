using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class StringAppendProbe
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
        var module=NativeLibrary.Load(path);
        try
        {
            var lengths=new List<int>();
            for(int i=0;i<130;i++) lengths.Add(i);
            lengths.AddRange(new[]{191,192,193,255,256,257,511,512,513,1024,4096});
            var report=new Report {Implementation=implementation};
            foreach(string export in new[]{"append","concat_loop","self_append","dynamic_append"})
            {
                var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,export));
                var counts=export=="self_append" ? new List<int>{0,1,2,3,4,5,6,7,8,9,10,11,12,16} : lengths;
                foreach(int count in counts)
                    for(int kind=0;kind<4;kind++)
                    {
                        int actual=kernel(count,kind),expected=Oracle(export,count,kind);
                        if(actual!=expected) throw new InvalidOperationException(implementation+" "+export+" "+count+"/"+kind+": "+actual+" != "+expected);
                        report.Outputs.Add(new Row {Export=export,Count=count,Kind=kind,Actual=actual});
                    }
            }
            return report;
        }
        finally {NativeLibrary.Free(module);}
    }
    public static int Oracle(string export,int count,int kind)
    {
        string[] pieces={"A","中","😀","e\u0301\0"};
        int repeats=export=="self_append" ? 1<<count : export=="dynamic_append" ? count+1 : count;
        var text=new StringBuilder();
        for(int i=0;i<repeats;i++) text.Append(pieces[kind]);
        byte[] bytes=Encoding.UTF8.GetBytes(text.ToString());
        int hash=17;
        foreach(byte b in bytes) hash=unchecked(hash*16777619)^b;
        return (hash^bytes.Length)&2147483647;
    }
}
