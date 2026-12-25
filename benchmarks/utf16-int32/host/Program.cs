using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using TinyCsvParser.TypeConverters;

if(args is ["parseheap",var native,var hex])
{
    char[] input=Enumerable.Range(0,hex.Length/4).Select(i=>(char)Convert.ToInt32(hex.Substring(i*4,4),16)).ToArray();
    Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Parse(native,input)));
    return;
}
if(args is ["heap",var library,var count,var kind])
{
    Console.WriteLine(JsonSerializer.Serialize(HeapObservation.RunBuffer(library,"buffer",int.Parse(count),int.Parse(kind))));
    return;
}
if(args.Length!=3)throw new ArgumentException("<csharp|original|native.dll> <label> <records.gz>");
using var stream=new GZipStream(File.Create(args[2]),CompressionLevel.SmallestSize);
var report=args[0] switch
{
    "csharp"=>Utf16Int32Probe.Validate(Sharpest.Text.Utf16Parser.TryParseInt32,args[1],stream),
    "original"=>Utf16Int32Probe.Validate(new Int32Converter().TryConvert,args[1],stream),
    _=>Utf16Int32Probe.Run(Path.GetFullPath(args[0]),args[1],stream)
};
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Report=report}));

static partial class HeapObservation
{
    public static object Parse(string path,char[] input)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path)),output=Marshal.AllocHGlobal(4);
        var pin=GCHandle.Alloc(input,GCHandleType.Pinned);
        try
        {
            var parse=Marshal.GetDelegateForFunctionPointer<Utf16Int32Probe.NativeParser>(NativeLibrary.GetExport(module,"parse_utf16"));
            nint pointer=input.Length==0?0:pin.AddrOfPinnedObject();
            bool expected=new Int32Converter().TryConvert(input,out int expectedValue);
            int Run()
            {
                Marshal.WriteInt32(output,123);
                int status=parse(pointer,input.Length,output);
                if(status!=(expected?1:0)||Marshal.ReadInt32(output)!=expectedValue)throw new InvalidOperationException("Observed parse differs");
                return status;
            }
            _=Run();object control,observed;
            var imports=Imports(module);
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("Heap control failed");
                control=observer.BufferResult("iat-control",17,0,0);
            }
            using(var observer=new Observer(module))observed=observer.BufferResult("parse_utf16",input.Length,0,Run());
            return new{Runtime=Environment.Version.ToString(),Input=input.Select(c=>(int)c),Expected=expected,Value=expectedValue,Control=control,Observed=observed};
        }
        finally {pin.Free();Marshal.FreeHGlobal(output);NativeLibrary.Free(module);}
    }
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();
}
