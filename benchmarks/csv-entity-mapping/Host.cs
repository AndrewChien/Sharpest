using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class Host
{
    private delegate int Call(ReadOnlySpan<char> input,int split,int flags,int order,out int number,out int flag,out int record,out int line,out int column);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NativeCall(nint input,int length,int split,int flags,int order,out int number,out int flag,out int record,out int line,out int column);
    private sealed record Case(string Input,int Split,int Flags);
    private static unsafe int Invoke(NativeCall call,ReadOnlySpan<char> input,int split,int flags,int order,out int number,out int flag,out int record,out int line,out int column)
    { fixed(char* data=input)return call((nint)data,input.Length,split,flags,order,out number,out flag,out record,out line,out column); }
    private static IEnumerable<Case> Cases()
    {
        for(int code=0;code<=char.MaxValue;code++)
        {
            yield return new(new string((char)code,1)+"True",1,0);
            yield return new("7"+new string((char)code,1),1,0);
        }
        string[] numbers=["","7","-2147483648","2147483647","2147483648","-2147483649","+0","-0"," 17\t\0\0","17\0 ","\0","\u2000","\u0085","\u00a0","\ud800","\udfff","1_2","１２","true","1e2","--1"];
        string[] flags=["","True","False","TRUE","false","TrUe"," TRUE","False\0","\u2000","7"];
        foreach(string number in numbers)
        foreach(string flag in flags)
        foreach(int leftFlags in new[]{0,1,3})
        foreach(int rightFlags in new[]{0,1,3})
        {
            string left=leftFlags==0?number:"\""+number+"\"",right=rightFlags==0?flag:"\""+flag+"\"";
            yield return new(left+right,left.Length,leftFlags|(rightFlags<<2));
        }
        foreach(string text in new[]{"\"7\\7\"","\"7\\\\\"","\"7\\\"\"","\"7\"\"\"","\"\"","\"\\\"\""})
            yield return new(text+"\"True\"",text.Length,15);
        foreach(int length in new[]{7,9,10,511,512,513,4096})
        foreach(char c in new[]{'7',' ','\u2000'})yield return new(new string(c,length)+"False",length,0);
    }
    private static string Field(string input,int flags)
    {
        if((flags&2)!=0)
        {
            string content=input[1..^1];var decoded=new StringBuilder();
            for(int i=0;i<content.Length;i++)
            {
                if(content[i]=='\\'&&i+1<content.Length&&content[i+1] is '\\' or '"')i++;
                decoded.Append(content[i]);
            }
            return decoded.ToString();
        }
        return (flags&1)!=0&&input.Length>=2?input[1..^1]:input;
    }
    private static int[] Expected(Case item,int order)
    {
        string left=Field(item.Input[..item.Split],item.Flags&3),right=Field(item.Input[item.Split..],item.Flags>>2);
        bool integer=int.TryParse(left,NumberStyles.Integer,CultureInfo.InvariantCulture,out int number);
        bool flag=right.Equals("True",StringComparison.OrdinalIgnoreCase);
        bool boolean=flag||right.Equals("False",StringComparison.OrdinalIgnoreCase);
        int column=order==0?(!integer?0:!boolean?1:-1):(!boolean?1:!integer?0:-1);
        return column<0?[1,number,flag?1:0,-1,-1,-1]:[0,0,0,17,23,column];
    }
    private static int[] Read(Call call,Case item,int order)
    {
        int status=call(item.Input,item.Split,item.Flags,order,out int number,out int flag,out int record,out int line,out int column);
        return [status,number,flag,record,line,column];
    }
    public static void Main(string[] args)
    {
        if(args.Length!=2)throw new ArgumentException("<csharp|native.dll> <records.jsonl.gz>");
        bool csharp=args[0]=="csharp";string? path=csharp?null:Path.GetFullPath(args[0]);
        nint module=csharp?0:NativeLibrary.Load(path!);
        try
        {
            Call mapped=EntityProbe.Map,direct=EntityProbe.Direct;
            if(!csharp)
            {
                var mapRaw=Marshal.GetDelegateForFunctionPointer<NativeCall>(NativeLibrary.GetExport(module,"map"));
                var directRaw=Marshal.GetDelegateForFunctionPointer<NativeCall>(NativeLibrary.GetExport(module,"direct_map"));
                mapped=(ReadOnlySpan<char> input,int split,int flags,int order,out int n,out int f,out int r,out int l,out int c)=>Invoke(mapRaw,input,split,flags,order,out n,out f,out r,out l,out c);
                direct=(ReadOnlySpan<char> input,int split,int flags,int order,out int n,out int f,out int r,out int l,out int c)=>Invoke(directRaw,input,split,flags,order,out n,out f,out r,out l,out c);
            }
            int records=0;
            using(var file=File.Create(args[1]))
            using(var gzip=new GZipStream(file,CompressionLevel.SmallestSize))
            using(var writer=new StreamWriter(gzip,new UTF8Encoding(false)))
            foreach(var item in Cases())foreach(int order in new[]{0,1})
            {
                int[] left=Read(mapped,item,order),right=Read(direct,item,order),expected=Expected(item,order);
                if(!left.SequenceEqual(expected)||!right.SequenceEqual(expected))throw new InvalidOperationException("Entity output mismatch "+JsonSerializer.Serialize(new{item.Split,item.Flags,order,Codes=item.Input.Select(c=>(int)c),left,right,expected}));
                writer.WriteLine(JsonSerializer.Serialize(new{Codes=item.Input.Select(c=>(int)c).ToArray(),item.Split,item.Flags,Order=order,Mapped=left,Direct=right}));records++;
            }
            List<object> heap=[];
            if(!csharp)foreach(int count in new[]{0,1,7,9,10,17,257,4096})foreach(int order in new[]{0,1})foreach(string export in new[]{"buffer","direct_buffer"})heap.Add(HeapObservation.RunBuffer(path!,export,count,order));
            Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Records=records,Outputs=records*2,LibrarySha256=path is null?null:Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))),Heap=heap}));
        }
        finally {if(module!=0)NativeLibrary.Free(module);}
    }
}
