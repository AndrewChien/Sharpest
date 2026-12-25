using System.Runtime.InteropServices;
using System.Text.Json;

if(args.Length!=2) throw new ArgumentException("<native.dll> <inputs.bin>");
using var reader=new BinaryReader(File.OpenRead(args[1]));
int count=reader.ReadInt32();
var rows=new List<object>();
for(int i=0;i<count;i++)
{
    char[] first=Enumerable.Range(0,reader.ReadInt32()).Select(_=>(char)reader.ReadUInt16()).ToArray();
    char[] second=Enumerable.Range(0,reader.ReadInt32()).Select(_=>(char)reader.ReadUInt16()).ToArray();
    _=reader.ReadInt32();int expected=reader.ReadInt32();
    var a=GCHandle.Alloc(first,GCHandleType.Pinned);var b=GCHandle.Alloc(second,GCHandleType.Pinned);
    try {rows.Add(HeapObservation.Utf16(args[0],i,first.Length==0?0:a.AddrOfPinnedObject(),first.Length,
        second.Length==0?0:b.AddrOfPinnedObject(),second.Length,expected));}
    finally {b.Free();a.Free();}
}
if(reader.BaseStream.Position!=reader.BaseStream.Length) throw new InvalidOperationException("Trailing input.");
Console.WriteLine(JsonSerializer.Serialize(rows));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Utf16Kernel(nint first,int n,nint second,int m);
    public static object Utf16(string path,int index,nint a,int n,nint b,int m,int expected)
    {
        nint module=NativeLibrary.Load(Path.GetFullPath(path));
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<Utf16Kernel>(NativeLibrary.GetExport(module,"distance"));
            if(kernel(a,n,b,m)!=expected) throw new InvalidOperationException("Warmup differs.");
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
                int actual=kernel(a,n,b,m);
                if(actual!=expected) throw new InvalidOperationException("Observed result differs.");
                return new {Case=index,FirstLength=n,SecondLength=m,Calibration=calibration,Heap=observer.BufferResult("distance",m,0,actual)};
            }
        }
        finally {NativeLibrary.Free(module);}
    }
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();
}
