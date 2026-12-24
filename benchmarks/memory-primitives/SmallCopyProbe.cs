using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Sharpest.Compiler;

namespace Sharpest.MemoryPrimitives;

public static class SmallCopyProbe
{
    public static readonly int[] Lengths=Enumerable.Range(0,34).Concat(new[]{63,64,65,127,128,129}).ToArray();
    public sealed record Row(int Length,int SourceOffset,int DestinationOffset,int Side,string Mode,string SHA256);
    public sealed record Report(int PageBytes,int NullZeroLengthCalls,List<Row> Rows);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Copy(nint destination,nint source,int length);

    public static async Task<string> BuildAsync(string path,bool optimize)
    {
        var compilation=Compilation.Create(new SourceFile("copy.sp","static class Program { static void Append(ref string a,in string b) { a+=b; } static int Main()=>0; }"));
        if(!compilation.Success) throw new Exception(string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm()+"""
            define void @copy_small(ptr %destination, ptr %source, i32 %length) {
              %wide = zext i32 %length to i64
              call void @sharpest_copy_string_bytes(ptr %destination, ptr %source, i64 %wide)
              ret void
            }
            """;
        var obj=Path.ChangeExtension(path,".obj");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(Path.ChangeExtension(path,".ll"),ir);
        NativeLlvm.EmitObject(ir,obj,optimize,compilation.Lir!.LayoutTypes,Path.ChangeExtension(path,".codegen.ll"));
        var tc=NativeToolchain.Discover();
        var result=await ProcessRunner.RunAsync(tc.LinkerPath,
            ["/nologo","/machine:x64","/dll","/noentry","/nodefaultlib","/opt:ref","/opt:icf","/Brepro",$"/out:{path}",
             obj,tc.Kernel32Path,tc.RuntimeLibraryPath!,Path.Combine(Path.GetDirectoryName(tc.RuntimeLibraryPath!)!,"libvcruntime.lib"),"/export:copy_small"]);
        if(result.ExitCode!=0) throw new Exception(result.StandardOutput+result.StandardError);
        return path;
    }

    public static Report Run(string path)
    {
        if(Environment.SystemPageSize!=4096) throw new Exception("This fixture requires 4096-byte pages.");
        nint module=NativeLibrary.Load(path);
        try
        {
            var copy=Marshal.GetDelegateForFunctionPointer<Copy>(NativeLibrary.GetExport(module,"copy_small"));
            copy(0,0,0);
            using var source=new Buffer();using var destination=new Buffer();
            byte[] initialSource=Enumerable.Range(0,4096).Select(i=>unchecked((byte)(i*73+19))).ToArray();
            byte[] initialDestination=Enumerable.Range(0,4096).Select(i=>unchecked((byte)(i*29+23))).ToArray();
            var rows=new List<Row>();
            foreach(int length in Lengths)
            for(int side=0;side<2;side++)
            for(int fromOffset=0;fromOffset<16;fromOffset++)
            for(int toOffset=0;toOffset<16;toOffset++)
            {
                int from=side==0 ? fromOffset : 4096-length-fromOffset;
                int to=side==0 ? toOffset : 4096-length-toOffset;
                Marshal.Copy(initialSource,0,source.Address,4096);Marshal.Copy(initialDestination,0,destination.Address,4096);
                var expected=(byte[])initialDestination.Clone();Array.Copy(initialSource,from,expected,to,length);
                copy(destination.Address+to,source.Address+from,length);
                string digest=Check(destination.Address,expected);Check(source.Address,initialSource);
                rows.Add(new(length,fromOffset,toOffset,side,"separate",digest));
            }
            foreach(int length in Lengths)
            for(int side=0;side<2;side++)
            for(int offset=0;offset<16;offset++)
            foreach(string mode in new[]{"following","preceding"})
            {
                int start=side==0 ? offset : 4096-2*length-offset;
                int from=mode=="following" ? start : start+length;
                int to=mode=="following" ? start+length : start;
                Marshal.Copy(initialSource,0,source.Address,4096);
                var expected=(byte[])initialSource.Clone();Array.Copy(expected,from,expected,to,length);
                copy(source.Address+to,source.Address+from,length);
                rows.Add(new(length,offset,offset,side,mode,Check(source.Address,expected)));
            }
            return new(4096,1,rows);
        }
        finally { NativeLibrary.Free(module); }
    }

    private static string Check(nint address,byte[] expected)
    {
        byte[] actual=new byte[4096];Marshal.Copy(address,actual,0,actual.Length);
        if(!actual.AsSpan().SequenceEqual(expected)) throw new Exception("Small copy changed a byte outside its contract.");
        return Convert.ToHexString(SHA256.HashData(actual));
    }
    private sealed class Buffer:IDisposable
    {
        private readonly nint reservation;
        public nint Address {get;}
        public Buffer()
        {
            reservation=VirtualAlloc(0,12288,8192,1);
            if(reservation==0) throw new Exception("Cannot reserve guard pages.");
            Address=VirtualAlloc(reservation+4096,4096,4096,4);
            if(Address==0) { VirtualFree(reservation,0,32768);throw new Exception("Cannot commit buffer."); }
        }
        public void Dispose() { if(!VirtualFree(reservation,0,32768)) throw new Exception("Cannot release buffer."); }
    }
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint kind,uint protection);
    [DllImport("kernel32",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool VirtualFree(nint address,nuint size,uint kind);
}
