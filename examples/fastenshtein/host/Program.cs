using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

if(args.Length!=3) throw new ArgumentException("<native.dll> <first-utf8-file> <second-utf8-file>");
// Strict file decoding is the host boundary; the native ABI receives UTF-16 units.
var encoding=new UTF8Encoding(false,true);
char[] first=File.ReadAllText(args[1],encoding).ToCharArray(),second=File.ReadAllText(args[2],encoding).ToCharArray();
nint module=NativeLibrary.Load(Path.GetFullPath(args[0]));
var a=GCHandle.Alloc(first,GCHandleType.Pinned);
var b=GCHandle.Alloc(second,GCHandleType.Pinned);
try
{
    var distance=Marshal.GetDelegateForFunctionPointer<Distance>(NativeLibrary.GetExport(module,"distance"));
    int result=distance(first.Length==0?0:a.AddrOfPinnedObject(),first.Length,second.Length==0?0:b.AddrOfPinnedObject(),second.Length);
    Console.WriteLine(JsonSerializer.Serialize(new {FirstCodeUnits=first.Length,SecondCodeUnits=second.Length,Distance=result}));
}
finally {b.Free();a.Free();NativeLibrary.Free(module);}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Distance(nint first,int firstLength,nint second,int secondLength);
