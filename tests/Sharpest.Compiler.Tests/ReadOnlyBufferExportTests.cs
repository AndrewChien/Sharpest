using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ReadOnlyBufferExportTests
{
    private const string Source="""
        using System;
        static class Api
        {
            public static int Sum(ReadOnlySpan<byte> data,int seed)
            {
                int result=seed;
                foreach (byte value in data) result+=value;
                return result;
            }
            public static int Mixed(ReadOnlySpan<byte> a,int x,ReadOnlySpan<byte> b,int y,ReadOnlySpan<byte> c,int z)
                =>Sum(a,x*3)+Sum(b,y*5)+Sum(c,z*7);
            public static int Unused(ReadOnlySpan<byte> data)=>17;
            public static void Accept(ReadOnlySpan<byte> data) { int n=data.Length; }
        }
        """;

    [Theory]
    [InlineData("Span<bool>")]
    [InlineData("ReadOnlySpan<bool>")]
    [InlineData("byte[]")]
    [InlineData("int[]")]
    public void Unsupported_buffer_element_and_owner_forms_remain_rejected(string type)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("invalid.sp",$"using System; static class Api {{ public static int Run({type} data)=>0; }}"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<ArgumentException>(()=>compilation.EmitLibraryLlvm([new("run","Api.Run")]));
    }

    [Theory]
    [InlineData("in")]
    [InlineData("ref")]
    [InlineData("out")]
    public void Reference_view_parameters_remain_rejected_by_source_rules(string mode)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("invalid.sp",$"using System; static class Api {{ public static int Run({mode} ReadOnlySpan<byte> data)=>0; }}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3013");
    }

    [Fact]
    public void Export_wrapper_expands_views_checks_descriptors_and_keeps_shared_aliases()
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("abi.sp",Source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        string ir=compilation.EmitLibraryLlvm([new("mixed","Api.Mixed")]);
        string wrapper=ir[ir.IndexOf("define i32 @sharpest_export_mixed",StringComparison.Ordinal)..];
        Assert.Contains("(ptr %a0_data, i32 %a0_length, i32 %a1, ptr %a2_data, i32 %a2_length, i32 %a3, ptr %a4_data, i32 %a4_length, i32 %a5)",wrapper);
        Assert.Contains("icmp slt i32 %a4_length, 0",wrapper);
        Assert.Contains("label %invalid, label %valid",wrapper);
        Assert.Contains("@ExitProcess(i32 70)",wrapper);
        Assert.DoesNotContain("noalias",wrapper);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Foreign_views_preserve_shared_aliases_pinned_storage_and_stack_arguments(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("abi.sp",Source));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"buffers.dll"),
            [new("sum","Api.Sum"),new("mixed","Api.Mixed"),new("unused","Api.Unused"),new("accept","Api.Accept")],optimize);
        nint module=NativeLibrary.Load(built.LibraryPath);
        byte[] bytes=Enumerable.Range(0,128).Select(x=>(byte)(x*17)).ToArray();
        var pinned=GCHandle.Alloc(bytes,GCHandleType.Pinned);
        try
        {
            var sum=Marshal.GetDelegateForFunctionPointer<Sum>(NativeLibrary.GetExport(module,"sum"));
            var mixed=Marshal.GetDelegateForFunctionPointer<Mixed>(NativeLibrary.GetExport(module,"mixed"));
            var unused=Marshal.GetDelegateForFunctionPointer<Unused>(NativeLibrary.GetExport(module,"unused"));
            var accept=Marshal.GetDelegateForFunctionPointer<Accept>(NativeLibrary.GetExport(module,"accept"));
            nint start=pinned.AddrOfPinnedObject();
            Assert.Equal(int.MinValue,sum(0,0,int.MinValue));
            Assert.Equal(17,unused(0,0));
            Assert.Equal(17,unused(start,bytes.Length));
            accept(0,0);
            foreach(int offset in new[]{0,1,7,31})
            foreach(int length in new[]{0,1,2,16,65})
            {
                Assert.Equal(unchecked(int.MaxValue+bytes.Skip(offset).Take(length).Sum(b=>(int)b)),sum(start+offset,length,int.MaxValue));
                int expected=bytes.Take(length).Sum(b=>(int)b)+bytes.Skip(offset).Take(length).Sum(b=>(int)b)+bytes.Take(length).Sum(b=>(int)b)-15+35-77;
                Assert.Equal(expected,mixed(start,length,-5,start+offset,length,7,start,length,-11));
            }
            bytes[0]=201;
            GC.Collect();GC.WaitForPendingFinalizers();
            Assert.Equal(201,sum(start,1,0));
            Assert.Equal(bytes,Enumerable.Range(0,bytes.Length).Select(i=>Marshal.ReadByte(start,i)).ToArray());
        }
        finally { pinned.Free();NativeLibrary.Free(module); }
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scanning_foreign_bytes_stops_at_guard_page(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("abi.sp",Source));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"guard.dll"),[new("sum","Api.Sum")],optimize);
        nint module=NativeLibrary.Load(built.LibraryPath);
        nint memory=VirtualAlloc(0,12288,0x3000,0x04);
        Assert.NotEqual(0,memory);
        try
        {
            Assert.True(VirtualProtect(memory,4096,0x01,out _));
            Assert.True(VirtualProtect(memory+8192,4096,0x01,out _));
            var sum=Marshal.GetDelegateForFunctionPointer<Sum>(NativeLibrary.GetExport(module,"sum"));
            foreach(int length in new[]{0,1,2,3,7,15,16,17,31,32,33,255,256,257,4095,4096})
            foreach(int side in new[]{0,1})
            {
                nint pointer=side==0?memory+4096:memory+8192-length;
                for(int i=0;i<length;i++) Marshal.WriteByte(pointer,i,(byte)(i*13));
                Assert.Equal(Enumerable.Range(0,length).Sum(i=>(byte)(i*13)),sum(pointer,length,0));
            }
        }
        finally { Assert.True(VirtualFree(memory,0,0x8000));NativeLibrary.Free(module); }
    }

    [WindowsTheory]
    [InlineData(false,0)]
    [InlineData(true,0)]
    [InlineData(false,1)]
    [InlineData(true,1)]
    [InlineData(false,2)]
    [InlineData(true,2)]
    public async Task Invalid_descriptor_aborts_before_unused_body_or_any_foreign_read(bool optimize,int kind)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("abi.sp",Source));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"invalid.dll"),
            [new("unused","Api.Unused"),new("mixed","Api.Mixed")],optimize);
        string call=kind switch
        {
            0=>"%ignored = call i32 @sharpest_export_unused(ptr null, i32 1)",
            1=>"%ignored = call i32 @sharpest_export_unused(ptr inttoptr(i64 1 to ptr), i32 -1)",
            _=>"%ignored = call i32 @sharpest_export_mixed(ptr null, i32 0, i32 7, ptr null, i32 1, i32 0, ptr null, i32 0, i32 0)"
        };
        string driver=$$"""
            target triple = "x86_64-pc-windows-msvc"
            declare i32 @sharpest_export_unused(ptr, i32)
            declare i32 @sharpest_export_mixed(ptr, i32, i32, ptr, i32, i32, ptr, i32, i32)
            declare dllimport void @ExitProcess(i32) noreturn
            define void @ffi_probe() {
              {{call}}
              call void @ExitProcess(i32 99)
              unreachable
            }
            """;
        string obj=Path.Combine(directory.Path,"driver.obj"),exe=Path.Combine(directory.Path,"driver.exe");
        NativeLlvm.EmitObject(driver,obj,optimize);
        var toolchain=NativeToolchain.Discover();
        var linked=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/entry:ffi_probe","/subsystem:console","/nodefaultlib",$"/out:{exe}",obj,built.ObjectPath,toolchain.Kernel32Path]);
        Assert.True(linked.ExitCode==0,linked.StandardOutput+linked.StandardError);
        Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Sum(nint data,int length,int seed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Unused(nint data,int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Accept(nint data,int length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Mixed(nint a,int aLength,int x,nint b,int bLength,int y,nint c,int cLength,int z);
    [DllImport("kernel32",SetLastError=true)] private static extern nint VirtualAlloc(nint address,nuint size,uint type,uint protection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualProtect(nint address,nuint size,uint protection,out uint oldProtection);
    [DllImport("kernel32",SetLastError=true)] private static extern bool VirtualFree(nint address,nuint size,uint type);
}
