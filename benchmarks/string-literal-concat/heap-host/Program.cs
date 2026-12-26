using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=2)throw new ArgumentException("<native.dll> <cases.json>");
string path=Path.GetFullPath(args[0]);
var cases=JsonSerializer.Deserialize<Case[]>(File.ReadAllText(args[1]))!;
var rows=cases.Select((c,index)=>HeapObservation.Observe(path,index,c)).ToArray();
Console.WriteLine(JsonSerializer.Serialize(new{Library=path,SHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
    Runtime=Environment.Version.ToString(),PID=Environment.ProcessId,Rows=rows}));

sealed record Case(string Export,int First,int Second,int Expected);

static partial class HeapObservation
{
    public static object Observe(string path,int index,Case c)
    {
        nint module=NativeLibrary.Load(path);
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<BufferKernel>(NativeLibrary.GetExport(module,c.Export));
            if(kernel(c.First,c.Second)!=c.Expected)throw new InvalidOperationException("Warmup differs");
            var imports=Imports(module);object calibration;
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ObservedProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("IAT calibration failed");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using(var observer=new Observer(module))
            {
                int actual=kernel(c.First,c.Second);
                if(actual!=c.Expected)throw new InvalidOperationException("Observed output differs");
                return new{Case=index,Input=c,Calibration=calibration,Heap=observer.BufferResult(c.Export,c.First,c.Second,actual)};
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ObservedProcessHeap();
}
