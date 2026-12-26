using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class Host
{
    private delegate int MappingCall(ReadOnlySpan<char> input,int split,int column,int mode,int flags,out int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int NativeCall(nint input,int length,int split,int column,int mode,int flags,out int value);
    private sealed record Case(string Input,int Split,int Column,int Flags);
    private static unsafe int Invoke(NativeCall call,ReadOnlySpan<char> input,int split,int column,int mode,int flags,out int value)
    {
        fixed(char* pointer=input)return call((nint)pointer,input.Length,split,column,mode,flags,out value);
    }
    private static IEnumerable<Case> Cases()
    {
        for(int code=0;code<=char.MaxValue;code++)yield return new(new string((char)code,1),0,1,0);
        string[] tokens=["","7","-2147483648","2147483647","2147483648","-2147483649","+0","-0"," 17\t\0\0","17\0 ","\0","\u2000","\u0085","\u00a0","\ud800","\udfff","1_2","１２","true","1e2","--1"];
        foreach(string token in tokens)
        {
            foreach(var pair in new[]{(token,0),("\""+token+"\"",1),("\""+token+"\"",3)})
            foreach(int column in new[]{0,1,2,int.MaxValue})yield return new("99"+pair.Item1,2,column,pair.Item2);
        }
        foreach(string text in new[]{"\"7\\7\"","\"7\\\\\"","\"7\\\"\"","\"7\"\"\"","\"\"","\"\\\"\""})
            yield return new(text,0,1,3);
        foreach(int length in new[]{7,9,10,511,512,513,4096})
        foreach(char c in new[]{'7',' ','\u2000'})yield return new(new string(c,length),0,1,0);
    }
    private static (int Status,int Value) Expected(Case item,int mode)
    {
        string field=item.Column>1?"":item.Column==0?item.Input[..item.Split]:item.Input[item.Split..];
        if(item.Column==1)
        {
            if((item.Flags&2)!=0)
            {
                string content=field[1..^1];var decoded=new StringBuilder();
                for(int i=0;i<content.Length;i++)
                {
                    if(content[i]=='\\'&&i+1<content.Length&&content[i+1] is '\\' or '"')i++;
                    decoded.Append(content[i]);
                }
                field=decoded.ToString();
            }
            else if((item.Flags&1)!=0&&field.Length>=2)field=field[1..^1];
        }
        if(mode==1&&string.IsNullOrWhiteSpace(field))return (1,0);
        bool success=int.TryParse(field,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value);
        return (success?2:0,value);
    }
    public static void Main(string[] args)
    {
        if(args.Length!=2)throw new ArgumentException("<csharp|native.dll> <records.jsonl.gz>");
        nint module=0;MappingCall mapped=FieldMappingProbe.Map,direct=FieldMappingProbe.Direct;
        try
        {
            if(args[0]!="csharp")
            {
                module=NativeLibrary.Load(Path.GetFullPath(args[0]));
                var map=Marshal.GetDelegateForFunctionPointer<NativeCall>(NativeLibrary.GetExport(module,"map"));
                var raw=Marshal.GetDelegateForFunctionPointer<NativeCall>(NativeLibrary.GetExport(module,"direct"));
                mapped=(ReadOnlySpan<char> input,int split,int column,int mode,int flags,out int value)=>Invoke(map,input,split,column,mode,flags,out value);
                direct=(ReadOnlySpan<char> input,int split,int column,int mode,int flags,out int value)=>Invoke(raw,input,split,column,mode,flags,out value);
            }
            int records=0;
            using(var zip=new GZipStream(File.Create(args[1]),CompressionLevel.SmallestSize))
            using(var writer=new StreamWriter(zip,new UTF8Encoding(false)))
                foreach(var item in Cases())foreach(int mode in new[]{0,1})
                {
                    var expected=Expected(item,mode);
                    int mapStatus=mapped(item.Input,item.Split,item.Column,mode,item.Flags,out int mapValue);
                    int directStatus=direct(item.Input,item.Split,item.Column,mode,item.Flags,out int directValue);
                    if((mapStatus,mapValue)!=expected||(directStatus,directValue)!=expected)throw new InvalidOperationException($"Output mismatch at record {records}");
                    writer.WriteLine(JsonSerializer.Serialize(new{Codes=item.Input.Select(c=>(int)c).ToArray(),item.Split,item.Column,Mode=mode,item.Flags,Mapped=new[]{mapStatus,mapValue},Direct=new[]{directStatus,directValue}}));
                    records++;
                }
            var heap=new List<JsonElement>();
            if(module!=0)
                foreach(int count in new[]{0,1,7,9,10,17,257,4096})foreach(int mode in new[]{0,1})
                {
                    var map=JsonSerializer.SerializeToElement(HeapObservation.RunBuffer(Path.GetFullPath(args[0]),"buffer",count,mode));
                    var raw=JsonSerializer.SerializeToElement(HeapObservation.RunBuffer(Path.GetFullPath(args[0]),"direct_buffer",count,mode));
                    int expected=FieldMappingProbe.Buffer(count,mode);
                    if(map.GetProperty("Output").GetInt32()!=expected||raw.GetProperty("Output").GetInt32()!=expected)throw new InvalidOperationException("Heap probe output mismatch");
                    heap.Add(map);heap.Add(raw);
                }
            Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Implementation=args[0],LibrarySha256=module==0?null:Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(args[0]))),Records=records,Outputs=records*2,Heap=heap}));
        }
        finally{if(module!=0)NativeLibrary.Free(module);}
    }
}
