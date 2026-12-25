using System.Runtime.InteropServices;
using System.Text.Json;

if(args.Length!=2) throw new ArgumentException("Host <records.dll> <records.tsv>");
byte[] data=File.ReadAllBytes(args[1]);
nint module=NativeLibrary.Load(Path.GetFullPath(args[0]));
var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
try
{
    var summarize=Marshal.GetDelegateForFunctionPointer<Summarize>(NativeLibrary.GetExport(module,"summarize"));
    nint pointer=data.Length==0?0:pin.AddrOfPinnedObject();
    int ok=summarize(pointer,data.Length,0),sum=summarize(pointer,data.Length,1);
    int count=summarize(pointer,data.Length,2),error=summarize(pointer,data.Length,3);
    Console.WriteLine(JsonSerializer.Serialize(new{Success=ok==1,Sum=sum,Count=count,ErrorOffset=error}));
    return ok==1?0:1;
}
finally {pin.Free();NativeLibrary.Free(module);}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Summarize(nint data,int byteLength,int part);
