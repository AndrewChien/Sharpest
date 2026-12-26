using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

if(args is ["heap",var heapLibrary,var count,var heapMode])
{
    Console.WriteLine(JsonSerializer.Serialize(HeapObservation.RunBuffer(Path.GetFullPath(heapLibrary),"buffer",int.Parse(count),int.Parse(heapMode))));
    return;
}
if(args is ["parseheap",var native,var hex,var parseMode])
{
    char[] input=Enumerable.Range(0,hex.Length/4).Select(i=>(char)Convert.ToInt32(hex.Substring(i*4,4),16)).ToArray();
    Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Parse(native,input,int.Parse(parseMode))));
    return;
}
if(args is ["time",var library,var label,var repeats])
{
    using var converter=new NativeConversion(library);
    int rounds=int.Parse(repeats);
    List<object> results=[];
    foreach(var item in new (string Name,string Text,int Mode)[]{("bool-true","TrUe",0),("bool-false","FALSE",0),
        ("bool-whitespace"," true ",0),("nullable-bool-empty","",1),("nullable-bool-null","\u3000",1),
        ("nullable-bool-false","false",1),("nullable-int-null","\u3000",2),("nullable-int-value"," \t-2147483648\r\n\0",2),
        ("nullable-int-overflow","2147483648",2),("nullable-int-zero-prefix",new string('0',4096)+"7",2),
        ("nullable-int-long-null",new string('\u3000',4096),2)})
    {
        converter.Set(item.Text);
        int expected=CsvConversionProbe.Original(item.Text,item.Mode,out int value);
        converter.ExpectedStatus=expected;converter.ExpectedValue=value;
        for(int i=0;i<2048;i++)converter.Invoke(item.Mode);
        var samples=new List<long>();
        for(int sample=0;sample<9;sample++)
        {
            long start=Stopwatch.GetTimestamp();
            for(int i=0;i<rounds;i++)converter.Invoke(item.Mode);
            samples.Add(Stopwatch.GetTimestamp()-start);
        }
        results.Add(new{Name=item.Name,item.Mode,Length=item.Text.Length,Rounds=rounds,Samples=samples});
    }
    Console.WriteLine(JsonSerializer.Serialize(new{Implementation=label,PID=Environment.ProcessId,Runtime=Environment.Version.ToString(),
        Frequency=Stopwatch.Frequency,Scope="Native convert call, copied output and per-call checks; excludes setup, loading and warmup",Results=results}));
    return;
}
if(args.Length!=3)throw new ArgumentException("<original|csharp|native.dll> <label> <records.gz>");
using var stream=new GZipStream(File.Create(args[2]),CompressionLevel.SmallestSize);
var report=args[0] switch
{
    "original"=>CsvConversionProbe.Validate(CsvConversionProbe.Original,args[1],stream),
    "csharp"=>CsvConversionProbe.Validate(CSharp,args[1],stream),
    _=>CsvConversionProbe.Run(Path.GetFullPath(args[0]),args[1],stream)
};
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Report=report}));

static int CSharp(ReadOnlySpan<char> input,int mode,out int value)
{
    value=0;
    if(mode==0){bool ok=Sharpest.Text.Utf16Parser.TryParseBoolean(input,out bool parsed);value=parsed?1:0;return ok?1:0;}
    if(mode==1){if(!Sharpest.Text.Utf16Parser.TryParseNullableBoolean(input,out bool? parsed))return 0;if(parsed is null)return 1;value=parsed.Value?1:0;return 2;}
    if(!Sharpest.Text.Utf16Parser.TryParseNullableInt32(input,out int? number))return 0;if(number is null)return 1;value=number.Value;return 2;
}

sealed class NativeConversion:IDisposable
{
    private readonly nint module,output;
    private readonly CsvConversionProbe.NativeParser parse;
    private GCHandle pin;
    private char[] data=[];
    public int ExpectedStatus {get;set;}
    public int ExpectedValue {get;set;}
    public NativeConversion(string path)
    {
        module=NativeLibrary.Load(Path.GetFullPath(path));output=Marshal.AllocHGlobal(4);
        parse=Marshal.GetDelegateForFunctionPointer<CsvConversionProbe.NativeParser>(NativeLibrary.GetExport(module,"convert"));
    }
    public void Set(string input)
    {
        if(pin.IsAllocated)pin.Free();data=input.ToCharArray();pin=GCHandle.Alloc(data,GCHandleType.Pinned);
    }
    public void Invoke(int mode)
    {
        Marshal.WriteInt32(output,123);
        int status=parse(data.Length==0?0:pin.AddrOfPinnedObject(),data.Length,mode,output);
        if(status!=ExpectedStatus||Marshal.ReadInt32(output)!=ExpectedValue)throw new InvalidOperationException("Timed output differs");
    }
    public void Dispose(){if(pin.IsAllocated)pin.Free();Marshal.FreeHGlobal(output);NativeLibrary.Free(module);}
}

static partial class HeapObservation
{
    public static object Parse(string path,char[] input,int mode)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path)),output=Marshal.AllocHGlobal(4);
        var pin=GCHandle.Alloc(input,GCHandleType.Pinned);
        try
        {
            var parse=Marshal.GetDelegateForFunctionPointer<CsvConversionProbe.NativeParser>(NativeLibrary.GetExport(module,"convert"));
            nint pointer=input.Length==0?0:pin.AddrOfPinnedObject();
            int expected=CsvConversionProbe.Original(input,mode,out int expectedValue);
            int Run()
            {
                Marshal.WriteInt32(output,123);
                int status=parse(pointer,input.Length,mode,output);
                if(status!=expected||Marshal.ReadInt32(output)!=expectedValue)throw new InvalidOperationException("Observed output differs");
                return status;
            }
            _=Run();
            object control=RunBuffer(path,"buffer",17,mode),observed;
            using(var observer=new Observer(module))observed=observer.BufferResult("convert",input.Length,mode,Run());
            return new{Runtime=Environment.Version.ToString(),Input=input.Select(c=>(int)c),Mode=mode,Expected=expected,Value=expectedValue,Control=control,Observed=observed};
        }
        finally{pin.Free();Marshal.FreeHGlobal(output);NativeLibrary.Free(module);}
    }
}
