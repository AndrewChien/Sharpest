using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Sharpest.Compiler;

namespace Sharpest.MemoryPrimitives;

public static class Probe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Fill(nint destination,int value,int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Copy(nint destination,nint source,int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int SourceFill(int count,int value);
    public sealed record Row(string Operation,int Length,int Offset,int Side,int Value,int Shift,string SHA256);
    public sealed record SourceRow(int Length,int Value,int Actual);
    public static readonly int[] Lengths=Enumerable.Range(0,66).Concat(new[]
        {95,96,97,127,128,129,255,256,257,511,512,513,1023,1024,1025,4095,4096,4097,65535,65536,65537,262144}).ToArray();
    public static readonly int[] Values={int.MinValue,-257,-1,0,1,127,128,255,256,int.MaxValue};

    public static async Task<string> BuildBackendAsync(string ir,string path,bool optimize)
    {
        var toolchain=NativeToolchain.Discover();
        var objectPath=Path.ChangeExtension(path,".obj");
        await File.WriteAllTextAsync(Path.ChangeExtension(path,".ll"),ir);
        NativeLlvm.EmitObject(ir,objectPath,optimize,codegenIrPath:Path.ChangeExtension(path,".codegen.ll"));
        var result=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/opt:ref","/opt:icf","/Brepro",
             $"/out:{path}",$"/map:{Path.ChangeExtension(path,".map")}",objectPath,toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,
             Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath!)!,"libvcruntime.lib"),"/export:fill","/export:copy","/export:move"]);
        if(result.ExitCode!=0) throw new Exception(result.StandardOutput+result.StandardError);
        return path;
    }

    public static object Run(string path)
    {
        if(Environment.SystemPageSize!=4096) throw new Exception("This guard-page fixture requires 4096-byte pages.");
        var module=NativeLibrary.Load(path);
        try
        {
            var fill=Get<Fill>(module,"fill");
            var copy=Get<Copy>(module,"copy");
            var move=Get<Copy>(module,"move");
            fill(0,255,0); copy(0,0,0); move(0,0,0);
            var rows=new List<Row>();
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach(int length in Lengths)
            {
                int pageBytes=((length+128+4095)/4096)*4096;
                using var source=new GuardedBuffer(pageBytes);
                using var destination=new GuardedBuffer(pageBytes);
                byte[] initialSource=new byte[pageBytes],initialDestination=new byte[pageBytes];
                for(int i=0;i<pageBytes;i++) { initialSource[i]=unchecked((byte)(i*73+19)); initialDestination[i]=unchecked((byte)(i*29+23)); }
                byte[] actualSource=new byte[pageBytes],actualDestination=new byte[pageBytes];
                for(int offset=0;offset<32;offset++)
                for(int side=0;side<2;side++)
                foreach(string operation in new[] {"fill","copy","forward","backward","self"})
                {
                    int value=Values[(length+offset+side)%Values.Length];
                    int shift=1+(offset*7+length)%31;
                    int sourceOffset=(offset*7+length)&31;
                    int from=side==0 ? sourceOffset : pageBytes-length-sourceOffset;
                    int start=side==0 ? offset : pageBytes-length-offset;
                    bool overlapping=operation is "forward" or "backward";
                    if(overlapping && side==1) start-=shift;
                    var expected=(byte[])initialDestination.Clone();
                    Marshal.Copy(initialSource,0,source.Address,pageBytes);
                    Marshal.Copy(initialDestination,0,destination.Address,pageBytes);
                    switch(operation)
                    {
                        case "fill":
                            expected.AsSpan(start,length).Fill(unchecked((byte)value));
                            fill(destination.Address+start,value,length);
                            break;
                        case "copy":
                            Array.Copy(initialSource,from,expected,start,length);
                            copy(destination.Address+start,source.Address+from,length);
                            break;
                        default:
                            int origin=start+(operation=="backward" ? shift : 0);
                            int target=start+(operation=="forward" ? shift : 0);
                            Array.Copy(expected,origin,expected,target,length);
                            move(destination.Address+target,destination.Address+origin,length);
                            break;
                    }
                    Marshal.Copy(source.Address,actualSource,0,pageBytes);
                    Marshal.Copy(destination.Address,actualDestination,0,pageBytes);
                    if(!actualSource.SequenceEqual(initialSource) || !actualDestination.SequenceEqual(expected))
                        throw new Exception($"{operation} {length}/{offset}/{side}: content or sentinel changed");
                    hash.AppendData(actualSource); hash.AppendData(actualDestination);
                    rows.Add(new(operation,length,offset,side,value,shift,Convert.ToHexString(hash.GetHashAndReset())));
                }
            }
            return new {PageSize=4096,NullZeroLengthCalls=3,Rows=rows};
        }
        finally {NativeLibrary.Free(module);}
    }

    public static List<SourceRow> RunSource(string path)
    {
        var module=NativeLibrary.Load(path);
        try
        {
            var fill=Get<SourceFill>(module,"source_fill");
            var rows=new List<SourceRow>();
            foreach(int length in Lengths.Concat(new[] {-1,int.MinValue,int.MaxValue}))
            foreach(int value in Values)
            {
                int actual=fill(length,value),expected=SourceExpected(length,value);
                if(actual!=expected) throw new Exception($"source fill {length}/{value}: {actual}!={expected}");
                rows.Add(new(length,value,actual));
            }
            return rows;
        }
        finally {NativeLibrary.Free(module);}
    }

    public static int SourceExpected(int count,int value)
    {
        if(count<0 || count>262144) return -1;
        int result=0;
        for(int i=0;i<count+32;i++)
        {
            int current=i>=16 && i<count+16 ? value&255 : (i*73+19)&255;
            result=(result+(i+1)*current)&65535;
        }
        return result;
    }

    private static T Get<T>(nint module,string name) where T:Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(module,name));

    private sealed class GuardedBuffer : IDisposable
    {
        private readonly nint reservation;
        public nint Address {get;}
        public GuardedBuffer(int pageBytes)
        {
            reservation=VirtualAlloc(0,(nuint)(pageBytes+8192),8192,1);
            if(reservation==0) throw new Exception("VirtualAlloc reserve failed: "+Marshal.GetLastWin32Error());
            Address=VirtualAlloc(reservation+4096,(nuint)pageBytes,4096,4);
            if(Address==0)
            {
                int error=Marshal.GetLastWin32Error();
                VirtualFree(reservation,0,32768);
                throw new Exception("VirtualAlloc commit failed: "+error);
            }
        }
        public void Dispose()
        {
            if(!VirtualFree(reservation,0,32768)) throw new Exception("VirtualFree failed: "+Marshal.GetLastWin32Error());
        }
    }
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint kind,uint protection);
    [DllImport("kernel32",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualFree(nint address,nuint size,uint kind);
}
