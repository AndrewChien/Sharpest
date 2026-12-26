using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 2) throw new ArgumentException("Expected Sharpest and Rust DLL paths.");
var reports = new List<object>();
foreach (var path in args)
{
    nint module = NativeLibrary.Load(Path.GetFullPath(path));
    try
    {
        var keep = Marshal.GetDelegateForFunctionPointer<Keep>(NativeLibrary.GetExport(module,"keep"));
        var pick = Marshal.GetDelegateForFunctionPointer<Pick>(NativeLibrary.GetExport(module,"pick"));
        var swapped = Marshal.GetDelegateForFunctionPointer<Swap>(NativeLibrary.GetExport(module,"swapped"));
        var headByte = Marshal.GetDelegateForFunctionPointer<Head>(NativeLibrary.GetExport(module,"head_byte"));
        var headChar = Marshal.GetDelegateForFunctionPointer<Head>(NativeLibrary.GetExport(module,"head_char"));
        long outputs = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Check(int expected,int actual)
        {
            if (expected != actual) throw new InvalidOperationException($"{path}: expected {expected}, got {actual}, output {outputs}");
            Span<byte> record=stackalloc byte[4];System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(record,actual);
            hash.AppendData(record);outputs++;
        }
        int[] edges=[int.MinValue,int.MinValue+1,-65536,-1,0,1,65535,65536,int.MaxValue];
        foreach (int a in edges)
        foreach (int b in edges)
        {
            Check(a,keep(a));Check(unchecked((b<<16)^a),swapped(a,b));
            foreach(int selector in edges)Check(selector!=0?a:b,pick(a,b,selector));
        }
        var random=new Random(163);
        for(int i=0;i<10000;i++)
        {
            int a=unchecked((int)random.NextInt64(int.MinValue,(long)int.MaxValue+1));
            int b=unchecked((int)random.NextInt64(int.MinValue,(long)int.MaxValue+1));
            Check(a,keep(a));Check(unchecked((b<<16)^a),swapped(a,b));Check(a,pick(a,b,-1));Check(b,pick(a,b,0));
        }
        unsafe
        {
            byte dataByte=0;char dataChar='\0';
            Check(0,headByte(0,0));Check(0,headChar(0,0));
            for(int value=0;value<=65535;value++)
            {
                dataByte=(byte)value;dataChar=(char)value;
                Check(dataByte,headByte((nint)(&dataByte),1));Check(value,headChar((nint)(&dataChar),1));
            }
        }
        reports.Add(new {Path=Path.GetFullPath(path),Sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),Outputs=outputs,OutputSha256=Convert.ToHexString(hash.GetHashAndReset())});
    }
    finally { NativeLibrary.Free(module); }
}
Console.WriteLine(JsonSerializer.Serialize(reports,new JsonSerializerOptions{WriteIndented=true}));

[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Keep(int value);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Pick(int first,int second,int selector);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Swap(int first,int second);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Head(nint data,int length);
