using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=2)throw new ArgumentException("<native.dll> <inputs.bin>");
string path=Path.GetFullPath(args[0]);
using var reader=new BinaryReader(File.OpenRead(args[1]));
int count=reader.ReadInt32();var rows=new List<object>();
for(int i=0;i<count;i++){
    char[] input=Enumerable.Range(0,reader.ReadInt32()).Select(_=>(char)reader.ReadUInt16()).ToArray();
    int[] config=Enumerable.Range(0,9).Select(_=>reader.ReadInt32()).ToArray();
    _=reader.ReadInt32();int expected=reader.ReadInt32();var before=(char[])input.Clone();
    var pin=GCHandle.Alloc(input,GCHandleType.Pinned);
    try {rows.Add(HeapObservation.Scan(path,i,input.Length==0?0:pin.AddrOfPinnedObject(),input.Length,config,expected));}
    finally {pin.Free();}
    if(!input.SequenceEqual(before))throw new InvalidOperationException("Foreign input changed");
}
if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidOperationException("Trailing input");
Console.WriteLine(JsonSerializer.Serialize(new{Library=path,SHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
    ProcessId=Environment.ProcessId,Runtime=Environment.Version.ToString(),Rows=rows}));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int CsvScan(nint data,int length,int mode,int delimiter,int quote,int escape,int skip,int comment,int ranges,int scratch,int saved);
    public static object Scan(string path,int index,nint data,int length,int[] c,int expected)
    {
        nint module=NativeLibrary.Load(path);
        try {
            var kernel=Marshal.GetDelegateForFunctionPointer<CsvScan>(NativeLibrary.GetExport(module,"csv_scan"));
            int Run()=>kernel(data,length,c[0],c[1],c[2],c[3],c[4],c[5],c[6],c[7],c[8]);
            if(Run()!=expected)throw new InvalidOperationException("Warmup differs");
            var imports=Imports(module);object calibration;
            using(var observer=new Observer(module)){
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("IAT calibration failed");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using(var observer=new Observer(module)){
                int output=Run();if(output!=expected)throw new InvalidOperationException("Observed output differs");
                return new{Case=index,InputLength=length,Arguments=c,Expected=expected,Calibration=calibration,
                    Heap=observer.BufferResult("csv_scan",length,c[0],output)};
            }
        }
        finally {NativeLibrary.Free(module);}
    }
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();
}
