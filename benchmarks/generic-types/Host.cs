using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=2)throw new ArgumentException("Expected Sharpest and Rust DLL paths.");
var reports=new List<object>();
foreach(var path in args)
{
    var module=NativeLibrary.Load(Path.GetFullPath(path));
    try
    {
        var select=Marshal.GetDelegateForFunctionPointer<Select>(NativeLibrary.GetExport(module,"choose_pair"));
        var pack=Marshal.GetDelegateForFunctionPointer<Binary>(NativeLibrary.GetExport(module,"pack"));
        var replace=Marshal.GetDelegateForFunctionPointer<Binary>(NativeLibrary.GetExport(module,"replace"));
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);long outputs=0;
        void Check(int expected,int actual)
        {
            if(expected!=actual)throw new InvalidOperationException($"{path}: output {outputs}: expected {expected}, actual {actual}");
            Span<byte> bytes=stackalloc byte[4];System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes,actual);hash.AppendData(bytes);outputs++;
        }
        void Run(int a,int b)
        {
            Check(unchecked((a<<16)^b),replace(a,b));
            Check(((byte)a<<16)^(char)b,pack(a,b));
            Check(a,select(a,b,-1));Check(b,select(a,b,0));Check(a,select(a,b,1));
        }
        int[] edges=[int.MinValue,int.MinValue+1,-65536,-1,0,1,255,256,65535,65536,int.MaxValue];
        foreach(var a in edges)foreach(var b in edges)Run(a,b);
        for(int value=0;value<=65535;value++)Run(value,65535-value);
        var random=new Random(164);
        for(int i=0;i<10000;i++)Run(unchecked((int)random.NextInt64(int.MinValue,(long)int.MaxValue+1)),unchecked((int)random.NextInt64(int.MinValue,(long)int.MaxValue+1)));
        reports.Add(new{Path=Path.GetFullPath(path),Sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),Outputs=outputs,OutputSha256=Convert.ToHexString(hash.GetHashAndReset())});
    }
    finally {NativeLibrary.Free(module);}
}
Console.WriteLine(JsonSerializer.Serialize(reports,new JsonSerializerOptions{WriteIndented=true}));

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Select(int a,int b,int selector);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]delegate int Binary(int a,int b);
