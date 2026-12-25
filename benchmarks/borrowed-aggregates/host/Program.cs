using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.BorrowedAggregateProbe;

if(args is ["heap",var native,var heapLength,var heapRounds,var heapSeed])
{
    Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),
        Report=HeapObservation.Run(Path.GetFullPath(native),int.Parse(heapLength),int.Parse(heapRounds),int.Parse(heapSeed))}));
    return;
}
if(args.Length!=3)throw new ArgumentException("<csharp|native.dll> <inputs.bin> <outputs.bin>");
nint module=0;
Kernel retained=Kernels.Retained,metadata=Kernels.Metadata,snapshot=Kernels.Snapshot;
if(args[0]!="csharp")
{
    module=NativeLibrary.Load(Path.GetFullPath(args[0]));
    retained=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"retained"));
    metadata=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"metadata"));
    snapshot=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"snapshot"));
}
int records=0;
try
{
    using var input=new BinaryReader(File.OpenRead(args[1]));
    using var output=new BinaryWriter(File.Create(args[2]));
    while(input.BaseStream.Position<input.BaseStream.Length)
    {
        int length=input.ReadInt32(),rounds=input.ReadInt32(),seed=input.ReadInt32();
        output.Write(retained(length,rounds,seed));output.Write(metadata(length,rounds,seed));output.Write(snapshot(length,rounds,seed));records++;
    }
}
finally {if(module!=0)NativeLibrary.Free(module);}
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Records=records,
    SHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[2])))}));
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Kernel(int length,int rounds,int seed);
