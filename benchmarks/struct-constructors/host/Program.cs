using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.ConstructorProbe;

if (args is ["heap",var native,var export,var count,var seed])
{
    var path=Path.GetFullPath(native);
    var result=export=="retained"?HeapObservation.Run(path,int.Parse(count),7,int.Parse(seed)):
        HeapObservation.RunBuffer(path,export,int.Parse(count),int.Parse(seed));
    Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Report=result}));
    return;
}
if(args.Length!=3)throw new ArgumentException("<csharp|native.dll> <inputs.bin> <outputs.bin>");
nint module=0;
Sum sum=Kernels.Sum; One stamp=Kernels.Stamp; Two evolve=Kernels.Evolve;
if(args[0]!="csharp")
{
    module=NativeLibrary.Load(Path.GetFullPath(args[0]));
    sum=Marshal.GetDelegateForFunctionPointer<Sum>(NativeLibrary.GetExport(module,"retained"));
    stamp=Marshal.GetDelegateForFunctionPointer<One>(NativeLibrary.GetExport(module,"stamp"));
    evolve=Marshal.GetDelegateForFunctionPointer<Two>(NativeLibrary.GetExport(module,"evolve"));
}
int records=0;
try
{
    using var input=new BinaryReader(File.OpenRead(args[1]));
    using var output=new BinaryWriter(File.Create(args[2]));
    while(input.BaseStream.Position<input.BaseStream.Length)
    {
        int a=input.ReadInt32(),b=input.ReadInt32(),c=input.ReadInt32(),kind=input.ReadInt32();
        output.Write(sum(a,b,c)); output.Write(stamp(kind)); output.Write(evolve(a,b));
        records++;
    }
}
finally {if(module!=0)NativeLibrary.Free(module);}
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Records=records,
    SHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[2])))}));

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Sum(int a,int b,int c);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int One(int value);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Two(int a,int b);
