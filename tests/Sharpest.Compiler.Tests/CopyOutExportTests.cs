using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CopyOutExportTests
{
    private const string Source="""
        using System;
        static class Api
        {
            public static int Run(ReadOnlySpan<byte> data,out int first,int seed,out int second,out int third,int scale,out int fourth)
            {
                first=seed;
                foreach(byte value in data) first+=value;
                second=first*scale;
                first=second-7;
                third=data.Length;
                fourth=first^third;
                return second;
            }
            public static void Set(out int value) { value=-2147483648; }
        }
        """;

    [Theory]
    [InlineData("ref int","value=0;")]
    [InlineData("in int","")]
    [InlineData("out int?","value=null;")]
    [InlineData("out bool","value=false;")]
    [InlineData("out Pair","value=default;")]
    public void Other_reference_parameters_remain_outside_the_C_ABI(string parameter,string body)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("invalid.sp",$$"""
            struct Pair { public int X; }
            static class Api { public static void Run({{parameter}} value) { {{body}} } }
            """));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<ArgumentException>(()=>compilation.EmitLibraryLlvm([new("run","Api.Run")]));
    }

    [Fact]
    public void Out_parameters_must_be_assigned_on_every_normal_return()
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("invalid.sp",
            "static class Api { public static int Run(int n,out int value) { if(n==0) return 0; value=7; return 1; } }"));
        Assert.False(compilation.Success);
    }

    [Fact]
    public void Wrapper_uses_private_slots_and_copies_outputs_after_the_internal_call()
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("copyout.sp",Source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        string ir=compilation.EmitLibraryLlvm([new("run","Api.Run")]);
        string wrapper=ir[ir.IndexOf("define i32 @sharpest_export_run",StringComparison.Ordinal)..];
        Assert.Contains("(ptr %a0_data, i32 %a0_length, ptr %a1, i32 %a2, ptr %a3, ptr %a4, i32 %a5, ptr %a6)",wrapper);
        Assert.Contains("%a6_output = alloca i32, align 4",wrapper);
        Assert.Contains("%a6_unaligned = icmp ne i64 %a6_lowbits, 0",wrapper);
        Assert.DoesNotContain("noalias",wrapper);
        Assert.DoesNotContain("load i32, ptr %a1,",wrapper);
        int call=wrapper.IndexOf("%result = call",StringComparison.Ordinal);
        int copy=wrapper.IndexOf("store i32 %a1_value, ptr %a1",StringComparison.Ordinal);
        Assert.True(call>0 && copy>call);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Foreign_aliases_observe_ordered_copyout_after_all_input_reads(bool optimize)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("copyout.sp",Source));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"copyout.dll"),
            [new("run","Api.Run"),new("set","Api.Set")],optimize);
        nint module=NativeLibrary.Load(built.LibraryPath),memory=Marshal.AllocHGlobal(64);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(module,"run"));
            var set=Marshal.GetDelegateForFunctionPointer<Set>(NativeLibrary.GetExport(module,"set"));
            byte[] data=Enumerable.Range(1,16).Select(i=>(byte)i).ToArray();
            foreach(int seed in new[]{int.MinValue,-7,0,int.MaxValue})
            foreach(int length in new[]{0,1,7,16})
            foreach(int alias in new[]{0,1,2})
            {
                Marshal.Copy(data,0,memory,data.Length);
                for(int at=16;at<64;at+=4) Marshal.WriteInt32(memory,at,0x12345678);
                int second=unchecked((seed+data.Take(length).Sum(b=>(int)b))*3);
                int first=unchecked(second-7),fourth=first^length;
                nint firstPointer=alias==2?memory:memory+20;
                nint secondPointer=alias==1?firstPointer:memory+28;
                nint thirdPointer=alias==1?firstPointer:memory+36;
                nint fourthPointer=alias==1?firstPointer:memory+44;
                Assert.Equal(second,run(length==0?0:memory,length,firstPointer,seed,secondPointer,thirdPointer,3,fourthPointer));
                Assert.Equal(alias==1?fourth:first,Marshal.ReadInt32(firstPointer));
                Assert.Equal(alias==1?fourth:second,Marshal.ReadInt32(secondPointer));
                Assert.Equal(alias==1?fourth:length,Marshal.ReadInt32(thirdPointer));
                Assert.Equal(fourth,Marshal.ReadInt32(fourthPointer));
                foreach(int at in new[]{16,24,32,40,48,52,56,60}) Assert.Equal(0x12345678,Marshal.ReadInt32(memory,at));
                if(alias!=2) Assert.Equal(data,Enumerable.Range(0,16).Select(i=>Marshal.ReadByte(memory,i)).ToArray());
            }
            set(memory+20);Assert.Equal(int.MinValue,Marshal.ReadInt32(memory,20));
        }
        finally {Marshal.FreeHGlobal(memory);NativeLibrary.Free(module);}
    }

    [WindowsTheory]
    [InlineData(false,0)]
    [InlineData(true,0)]
    [InlineData(false,1)]
    [InlineData(true,1)]
    [InlineData(false,2)]
    [InlineData(true,2)]
    public async Task Bad_outputs_abort_before_body_reads_or_earlier_copyback(bool optimize,int kind)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("copyout.sp",Source));
        using var directory=new TestDirectory();
        var built=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"invalid.dll"),[new("run","Api.Run")],optimize);
        string bad=kind switch {0=>"null",1=>"inttoptr(i64 1 to ptr)",_=>"inttoptr(i64 6 to ptr)"};
        // Earlier outputs and the input deliberately point at inaccessible addresses.
        // The last output must be rejected before the body or any copyback can touch them.
        string driver=$$"""
            target triple = "x86_64-pc-windows-msvc"
            declare i32 @sharpest_export_run(ptr, i32, ptr, i32, ptr, ptr, i32, ptr)
            declare dllimport void @ExitProcess(i32) noreturn
            define void @ffi_probe() {
              %result = call i32 @sharpest_export_run(ptr inttoptr(i64 4 to ptr), i32 1, ptr inttoptr(i64 4 to ptr), i32 7, ptr inttoptr(i64 8 to ptr), ptr inttoptr(i64 12 to ptr), i32 3, ptr {{bad}})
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

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run(nint data,int length,nint first,int seed,nint second,nint third,int scale,nint fourth);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Set(nint value);
}
