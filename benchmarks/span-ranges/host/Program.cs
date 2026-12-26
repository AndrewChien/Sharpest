using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Sharpest.SpanRangeProbe;
using TinyCsvParser.Models;

if(args is ["heap",var native,var heapLength,var heapRounds,var heapSeed])
{
    Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),
        Report=HeapObservation.Run(Path.GetFullPath(native),int.Parse(heapLength),int.Parse(heapRounds),int.Parse(heapSeed))}));
    return;
}
if(args.Length!=3)throw new ArgumentException("<csharp|native.dll> <inputs.bin> <outputs.bin>");
nint module=0;
Kernel retained=Kernels.Retained,empty=Kernels.Empty;
Window? window=null;
if(args[0]!="csharp")
{
    module=NativeLibrary.Load(Path.GetFullPath(args[0]));
    retained=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"retained"));
    empty=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"empty"));
    window=Marshal.GetDelegateForFunctionPointer<Window>(NativeLibrary.GetExport(module,"window"));
}
int records=0,originalComparisons=0;
try
{
    using var input=new BinaryReader(File.OpenRead(args[1]));
    using var output=new BinaryWriter(File.Create(args[2]));
    while(input.BaseStream.Position<input.BaseStream.Length)
    {
        int length=input.ReadInt32(),rounds=input.ReadInt32(),seed=input.ReadInt32();
        int result=retained(length,rounds,seed);
        if(module==0){if(result!=Original(length,rounds,seed))throw new InvalidOperationException("Original CsvRow mismatch");originalComparisons++;}
        output.Write(result);output.Write(empty(length,rounds,seed));
        var data=new char[Math.Max(length,0)];for(int i=0;i<data.Length;i++)data[i]=(char)(seed+i*17);
        int start=(rounds&int.MaxValue)%(data.Length+1),tail=(seed&int.MaxValue)%(data.Length-start+1);
        if(window is null)output.Write(Kernels.Window(data,start,tail));
        else unsafe{fixed(char* pointer=data)output.Write(window(pointer,data.Length,start,tail));}
        records++;
    }
}
finally {if(module!=0)NativeLibrary.Free(module);}
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Records=records,OriginalComparisons=originalComparisons,
    SHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[2])))}));

static int Original(int length,int rounds,int seed)
{
    if(length<0)return -1;
    var line=new char[length+2];line[0]='"';line[length+1]='"';
    for(int i=0;i<length;i++)line[i+1]=(char)(seed+i*17);
    CsvFieldRange[] ranges=[new(1,length,false,false),new(0,length+2,true,false)];
    CsvRow row=new(line,ranges,CsvOptions.Default,0,0);
    int total=0;
    for(int r=0;r<(rounds&7);r++)for(int i=0;i<4;i++){
        var field=row.GetSpan(i);total+=field.Length;
        if(field.Length>0)total+=field[0]+field[^1];
    }
    return total;
}
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Kernel(int length,int rounds,int seed);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
unsafe delegate int Window(char* data,int length,int start,int tail);
