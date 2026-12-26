using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.CsvRowProbe;
using TinyCsvParser.Models;

if(args is ["heap",var dll,var length,var mode,var seed])
{
    Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Report=HeapObservation.Run(Path.GetFullPath(dll),int.Parse(length),int.Parse(mode),int.Parse(seed))}));return;
}
if(args.Length!=3)throw new ArgumentException("<csharp|native.dll> <inputs.bin> <outputs.bin>");
nint module=0;NativeKernel? probe=null;
if(args[0]!="csharp")
{
    module=NativeLibrary.Load(Path.GetFullPath(args[0]));
    probe=Marshal.GetDelegateForFunctionPointer<NativeKernel>(NativeLibrary.GetExport(module,"probe"));
}
int records=0,comparisons=0;
try
{
    using var input=new BinaryReader(File.OpenRead(args[1]));using var output=new BinaryWriter(File.Create(args[2]));
    while(input.BaseStream.Position<input.BaseStream.Length)
    {
        int size=input.ReadInt32(),flags=input.ReadInt32(),quote=input.ReadInt32(),escape=input.ReadInt32(),index=input.ReadInt32();
        char[] line=new char[size+2];for(int i=0;i<size;i++)line[i+1]=(char)input.ReadUInt16();
        CsvFieldRange[] ranges=[new(1,size,(flags&1)!=0,(flags&2)!=0)];
        for(int path=0;path<2;path++)
        {
            int Invoke(int selector) {
                if(probe is null)return Kernels.Probe(line,flags,index,quote,escape,path,selector);
                unsafe {fixed(char* l=line)return probe(l,line.Length,flags,index,quote,escape,path,selector);}
            }
            int n=Invoke(-1);
            if(n<0||n>size)throw new InvalidOperationException("Invalid returned length");
            char[] result=new char[n];
            for(int i=0;i<n;i++) {int c=Invoke(i);if(c<0||c>65535)throw new InvalidOperationException("Invalid code unit/scratch");result[i]=(char)c;}
            if(module==0)
            {
                CsvRow original=new(line,ranges,new(';',(char)quote,(char)escape),17,23);
                ReadOnlySpan<char> expected=path==0?original.GetSpan(index):original.GetString(index);
                if(!result.AsSpan(0,n).SequenceEqual(expected))throw new InvalidOperationException("Original mismatch");comparisons++;
            }
            output.Write(n);for(int i=0;i<n;i++)output.Write((ushort)result[i]);
        }
        records++;
    }
}
finally {if(module!=0)NativeLibrary.Free(module);}
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Records=records,OriginalComparisons=comparisons,
    SHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[2])))}));

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
unsafe delegate int NativeKernel(char* line,int length,int flags,int index,int quote,int escape,int path,int selector);

namespace Sharpest.CompilerServices { [AttributeUsage(AttributeTargets.Method)] public sealed class ReadOnlyReceiverAttribute:Attribute {} }
