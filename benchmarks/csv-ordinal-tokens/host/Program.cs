using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

if(args is ["heap",var heapLibrary,var length,var heapMode])
{Console.WriteLine(JsonSerializer.Serialize(HeapObservation.RunBuffer(Path.GetFullPath(heapLibrary),"buffer",int.Parse(length),int.Parse(heapMode))));return;}
if(args is ["parseheap",var heapNative,var dataHex,var trueHex,var falseHex,var modeText])
{Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Parse(heapNative,Decode(dataHex),Decode(trueHex),Decode(falseHex),int.Parse(modeText))));return;}
if(args is ["metadata",var metadataLibrary])
{
    nint module=NativeLibrary.Load(Path.GetFullPath(metadataLibrary));
    try {var call=Marshal.GetDelegateForFunctionPointer<Metadata>(NativeLibrary.GetExport(module,"metadata"));Console.WriteLine(JsonSerializer.Serialize(Enumerable.Range(0,4).Select(call.Invoke).ToArray()));}
    finally{NativeLibrary.Free(module);}return;
}
if(args is ["time",var library,var label,var repeats])
{
    using var native=new OrdinalConversionProbe.Native(library);int rounds=int.Parse(repeats);var results=new List<object>();
    string prefix=new('中',4096);
    foreach(var item in new (string Name,string Data,string Truth,string Falsehood,int Mode)[]{
        ("bool-true","ThisIsTrue","ThisIsTrue","ThisIsFalse",0),("nullable-false","ThisIsFalse","ThisIsTrue","ThisIsFalse",1),
        ("case-reject","thisistrue","ThisIsTrue","ThisIsFalse",0),("equal-tokens","same","same","same",0),
        ("empty-tokens","","","",0),("nullable-space-token","\u3000","\u3000","",1),
        ("nul-token","\0","\0","\0x",0),("surrogate-token","中\ud800","中\ud800","中\udfff",0),
        ("long-true",prefix+"Y",prefix+"Y",prefix+"N",0),("long-false",prefix+"N",prefix+"Y",prefix+"N",1),
        ("long-mismatch",prefix+"Z",prefix+"Y",prefix+"N",0)})
    {
        native.Set(item.Data,item.Truth,item.Falsehood);
        int expected=OrdinalConversionProbe.Original(item.Data,item.Truth,item.Falsehood,item.Mode,out int expectedValue);
        void Run(){int status=native.Invoke(item.Mode,out int value);if(status!=expected||value!=expectedValue)throw new InvalidOperationException("Timed output differs");}
        for(int i=0;i<2048;i++)Run();var samples=new List<long>();
        for(int sample=0;sample<9;sample++){long start=Stopwatch.GetTimestamp();for(int i=0;i<rounds;i++)Run();samples.Add(Stopwatch.GetTimestamp()-start);}
        results.Add(new{item.Name,item.Mode,Length=item.Data.Length,TrueLength=item.Truth.Length,FalseLength=item.Falsehood.Length,Rounds=rounds,Samples=samples});
    }
    Console.WriteLine(JsonSerializer.Serialize(new{Implementation=label,PID=Environment.ProcessId,Runtime=Environment.Version.ToString(),Frequency=Stopwatch.Frequency,
        Scope="Native configured call, host loop, copied output and status/value checks; excludes setup, loading and warmup",Results=results}));return;
}
if(args.Length!=3)throw new ArgumentException("<original|csharp|native.dll> <label> <records.gz>");
using var stream=new GZipStream(File.Create(args[2]),CompressionLevel.SmallestSize);
var report=args[0] switch{"original"=>OrdinalConversionProbe.Validate(OrdinalConversionProbe.Original,args[1],stream),
    "csharp"=>OrdinalConversionProbe.Validate(CSharp,args[1],stream),_=>OrdinalConversionProbe.Run(args[0],args[1],stream)};
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Report=report}));

static string Decode(string hex)=>new(Enumerable.Range(0,hex.Length/4).Select(i=>(char)Convert.ToInt32(hex.Substring(i*4,4),16)).ToArray());
static int CSharp(ReadOnlySpan<char> data,ReadOnlySpan<char> truth,ReadOnlySpan<char> falsehood,int mode,out int value)
{
    var converter=new TinyCsvParser.Native.OrdinalBoolConverter(truth,falsehood);value=0;
    if(mode==0){bool ok=converter.TryConvert(data,out bool parsed);value=parsed?1:0;return ok?1:0;}
    if(!converter.TryConvertNullable(data,out bool? optional))return 0;if(optional is null)return 1;value=optional.Value?1:0;return 2;
}
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Metadata(int selector);

static partial class HeapObservation
{
    public static object Parse(string path,string data,string truth,string falsehood,int mode)
    {
        path=Path.GetFullPath(path);using var native=new OrdinalConversionProbe.Native(path);native.Set(data,truth,falsehood);
        nint module=NativeLibrary.Load(path);
        try
        {
            int expected=OrdinalConversionProbe.Original(data,truth,falsehood,mode,out int expectedValue);
            int Run(){int status=native.Invoke(mode,out int value);if(status!=expected||value!=expectedValue)throw new InvalidOperationException("Observed output differs");return status;}
            _=Run();object control=RunBuffer(path,"buffer",17,mode),observed;
            using(var observer=new Observer(module))observed=observer.BufferResult("convert",data.Length,mode,Run());
            return new{Runtime=Environment.Version.ToString(),Data=data.Select(c=>(int)c),Truth=truth.Select(c=>(int)c),Falsehood=falsehood.Select(c=>(int)c),Mode=mode,Expected=expected,Value=expectedValue,Control=control,Observed=observed};
        }
        finally{NativeLibrary.Free(module);}
    }
}
