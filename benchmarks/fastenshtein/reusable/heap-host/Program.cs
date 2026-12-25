using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=2) throw new ArgumentException("<native.dll> <inputs.bin>");
string path=Path.GetFullPath(args[0]);
using var reader=new BinaryReader(File.OpenRead(args[1]));
int count=reader.ReadInt32();
var rows=new List<object>();
for(int i=0;i<count;i++)
{
    char[] stored=Enumerable.Range(0,reader.ReadInt32()).Select(_=>(char)reader.ReadUInt16()).ToArray();
    char[] query=Enumerable.Range(0,reader.ReadInt32()).Select(_=>(char)reader.ReadUInt16()).ToArray();
    int rounds=reader.ReadInt32(),expected=reader.ReadInt32();
    var beforeA=(char[])stored.Clone();var beforeB=(char[])query.Clone();
    var a=GCHandle.Alloc(stored,GCHandleType.Pinned);var b=GCHandle.Alloc(query,GCHandleType.Pinned);
    try { rows.Add(HeapObservation.Reusable(path,i,stored.Length==0?0:a.AddrOfPinnedObject(),stored.Length,
        query.Length==0?0:b.AddrOfPinnedObject(),query.Length,expected,rounds)); }
    finally { b.Free();a.Free(); }
    if(!stored.SequenceEqual(beforeA)||!query.SequenceEqual(beforeB)) throw new InvalidOperationException("Foreign input changed.");
}
if(reader.BaseStream.Position!=reader.BaseStream.Length) throw new InvalidOperationException("Trailing input.");
Console.WriteLine(JsonSerializer.Serialize(new {Library=path,SHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
    ProcessId=Environment.ProcessId,Runtime=Environment.Version.ToString(),Rows=rows}));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Check(nint a,int n,nint b,int m,int expected,int rounds);

    public static object Reusable(string path,int index,nint a,int n,nint b,int m,int expected,int rounds)
    {
        nint module=NativeLibrary.Load(path);
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<Check>(NativeLibrary.GetExport(module,"check"));
            if(kernel(a,n,b,m,expected,rounds)!=0) throw new InvalidOperationException("Warmup differs.");
            if(kernel(0,0,0,0,1,1)!=2) throw new InvalidOperationException("Wrong-expected calibration did not fail.");
            var imports=Imports(module);object calibration;
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0) throw new InvalidOperationException("IAT calibration failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using(var observer=new Observer(module))
            {
                int result=kernel(a,n,b,m,expected,rounds);
                if(result!=0) throw new InvalidOperationException("Observed result differs.");
                return new {Case=index,StoredLength=n,QueryLength=m,Expected=expected,Rounds=rounds,WrongExpected=2,
                    Calibration=calibration,Heap=observer.BufferResult("check",n,rounds,result)};
            }
        }
        finally { NativeLibrary.Free(module); }
    }
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();
}
