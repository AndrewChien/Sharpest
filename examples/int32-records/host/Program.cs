using System.Runtime.InteropServices;
using System.Text.Json;

if(args.Length!=2 && !(args.Length==3 && args[2]=="--single-pass"))
    throw new ArgumentException("Host <records.dll> <records.tsv> [--single-pass]");
byte[] data=File.ReadAllBytes(args[1]);
nint module=NativeLibrary.Load(Path.GetFullPath(args[0]));
var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
try
{
    nint pointer=data.Length==0?0:pin.AddrOfPinnedObject();
    int ok,sum,count,error;
    if(args.Length==3)
    {
        var once=Marshal.GetDelegateForFunctionPointer<SummarizeOnce>(NativeLibrary.GetExport(module,"summarize_once"));
        ok=once(pointer,data.Length,out sum,out count,out error);
    }
    else
    {
        var summarize=Marshal.GetDelegateForFunctionPointer<Summarize>(NativeLibrary.GetExport(module,"summarize"));
        ok=summarize(pointer,data.Length,0);sum=summarize(pointer,data.Length,1);
        count=summarize(pointer,data.Length,2);error=summarize(pointer,data.Length,3);
    }
    Console.WriteLine(JsonSerializer.Serialize(new{Success=ok==1,Sum=sum,Count=count,ErrorOffset=error}));
    return ok==1?0:1;
}
finally {pin.Free();NativeLibrary.Free(module);}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Summarize(nint data,int byteLength,int part);

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int SummarizeOnce(nint data,int byteLength,out int sum,out int count,out int errorOffset);
