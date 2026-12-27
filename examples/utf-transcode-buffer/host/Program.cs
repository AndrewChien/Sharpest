using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

if(args.Length!=1)throw new ArgumentException("<sharpest.dll>");
nint module=NativeLibrary.Load(Path.GetFullPath(args[0]));
try
{
    var decode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"decode"));
    var encode=Marshal.GetDelegateForFunctionPointer<ConvertBuffer>(NativeLibrary.GetExport(module,"encode"));
    const string text="A\0中😀\ufeffe\u0301\uffff";
    byte[] source=new UTF8Encoding(false,true).GetBytes(text);
    char[] chars=Enumerable.Repeat((char)0xA55A,text.Length+3).ToArray();
    byte[] bytes=Enumerable.Repeat((byte)0xA5,source.Length+3).ToArray();
    var a=GCHandle.Alloc(source,GCHandleType.Pinned);
    var b=GCHandle.Alloc(chars,GCHandleType.Pinned);
    var c=GCHandle.Alloc(bytes,GCHandleType.Pinned);
    try
    {
        if(decode(a.AddrOfPinnedObject(),source.Length,b.AddrOfPinnedObject(),chars.Length,out int written,out int error)!=1||written!=text.Length||error!=-1)
            throw new InvalidOperationException("Decode status.");
        if(!chars.AsSpan(0,written).SequenceEqual(text.AsSpan())||chars.Skip(written).Any(value=>value!=0xA55A))
            throw new InvalidOperationException("Decode output.");
        if(encode(b.AddrOfPinnedObject(),written,c.AddrOfPinnedObject(),bytes.Length,out written,out error)!=1||written!=source.Length||error!=-1)
            throw new InvalidOperationException("Encode status.");
        if(!bytes.AsSpan(0,written).SequenceEqual(source)||bytes.Skip(written).Any(value=>value!=0xA5))
            throw new InvalidOperationException("Encode output.");
        char[] unchanged=(char[])chars.Clone();
        if(decode(a.AddrOfPinnedObject(),source.Length,b.AddrOfPinnedObject(),0,out written,out error)!=0||written!=0||error!=-1||!chars.SequenceEqual(unchanged))
            throw new InvalidOperationException("Insufficient capacity changed output.");
        source[0]=255;
        if(decode(a.AddrOfPinnedObject(),source.Length,b.AddrOfPinnedObject(),chars.Length,out written,out error)!=0||written!=0||error!=0||!chars.SequenceEqual(unchanged))
            throw new InvalidOperationException("Invalid input changed output.");
        Console.WriteLine(JsonSerializer.Serialize(new{Success=true,Runtime=Environment.Version.ToString(),CodeUnits=text.Length,Utf8Bytes=source.Length}));
    }
    finally{c.Free();b.Free();a.Free();}
}
finally{NativeLibrary.Free(module);}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int ConvertBuffer(nint source,int sourceLength,nint destination,int destinationLength,out int written,out int errorOffset);
