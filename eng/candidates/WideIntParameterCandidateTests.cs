using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into an isolated compiler checkout; never included in production tests.
public sealed class WideIntParameterCandidateTests
{
    private const string Source = """
        using System;
        using System.Runtime.CompilerServices;
        public static class Api {
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int Echo(int x) => x;
            [MethodImpl(MethodImplOptions.NoInlining)]
            static int Scalar(int x) => ((x*31)^(x>>17)) + x/3 - x%7;
            [MethodImpl(MethodImplOptions.NoInlining)]
            static int Recur(int n,int x) { if(n==0)return x; return Recur(n-1,Scalar(x)); }
            [MethodImpl(MethodImplOptions.NoInlining)]
            static int Change(int x,ref int target,out int copy) { target=target+x;copy=x;return x>>1; }
            public static int Run(int x) {
                int target=x;int copy;int result=Change(x,ref target,out copy);
                return Recur(5,x)^target^copy^result;
            }
            [MethodImpl(MethodImplOptions.NoInlining)]
            static int Eight(int a,int b,int c,int d,int e,int f,int g,int h) =>
                (a+b*3)^(c-d*7)^(e+f*11)^(g-h*17);
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int Blend(int a,int b,int c,int d,int e,int f,int g,int h) => Eight(a,b,c,d,e,f,g,h);
            [MethodImpl(MethodImplOptions.NoInlining)]
            static char Read(ReadOnlySpan<char> s,int index,ref int reads) { reads++;return s[index]; }
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int At(ReadOnlySpan<char> s,int index) {
                int reads=0;char value=Read(s,index,ref reads);return value+reads*65536;
            }
        }
        """;

    private static readonly NativeExport[] Exports =
        [new("echo","Api.Echo"),new("run","Api.Run"),new("blend","Api.Blend"),new("at","Api.At")];

    private static Compilation Compile()
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("wide-int.sp",Source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLibraryLlvm(Exports);
        Assert.Contains("i64 range(i64 0, 4294967296)",ir);
        Assert.Contains("define i32 @sharpest_export_echo(i32 %a0)",ir);
        Assert.Contains("define i32 @sharpest_export_at(ptr %a0_data, i32 %a0_length, i32 %a1)",ir);
        return compilation;
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Full_int_bits_signed_operations_recursion_refs_and_stack_arguments(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"integers.dll"),Exports,optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var echo=Marshal.GetDelegateForFunctionPointer<Unary>(NativeLibrary.GetExport(module,"echo"));
            var run=Marshal.GetDelegateForFunctionPointer<Unary>(NativeLibrary.GetExport(module,"run"));
            var blend=Marshal.GetDelegateForFunctionPointer<Eight>(NativeLibrary.GetExport(module,"blend"));
            var values=new List<int>{int.MinValue,int.MinValue+1,-65536,-32769,-32768,-1,0,1,7,32767,32768,65535,65536,int.MaxValue-1,int.MaxValue};
            uint bits=0x9E3779B9;
            for(var i=0;i<4096;i++) { bits=unchecked(bits*1664525+1013904223);values.Add(unchecked((int)bits)); }
            foreach(var x in values)
            {
                Assert.Equal(x,echo(x));
                var recur=x;
                for(var i=0;i<5;i++)recur=unchecked(((recur*31)^(recur>>17))+recur/3-recur%7);
                Assert.Equal(unchecked(recur^(x+x)^x^(x>>1)),run(x));
                int a=x,b=~x,c=int.MinValue,d=-17,e=int.MaxValue,f=65535,g=-1,h=unchecked(x+1);
                Assert.Equal(unchecked((a+b*3)^(c-d*7)^(e+f*11)^(g-h*17)),blend(a,b,c,d,e,f,g,h));
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Every_utf16_bit_pattern_survives_private_reader_and_public_bridge(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"reader.dll"),Exports,optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var at=Marshal.GetDelegateForFunctionPointer<At>(NativeLibrary.GetExport(module,"at"));
            var values=Enumerable.Range(0,65544).Select(i=>(char)(i-4)).ToArray();
            var pin=GCHandle.Alloc(values,GCHandleType.Pinned);
            try
            {
                for(var i=0;i<65536;i++)Assert.Equal(i+65536,at(pin.AddrOfPinnedObject()+8,65536,i));
                for(var i=0;i<7;i++)Assert.Equal(i+65536+257,at(pin.AddrOfPinnedObject()+8+514,7,i));
            }
            finally { pin.Free(); }
            Assert.Equal(Enumerable.Range(0,65544).Select(i=>(char)(i-4)),values);
        }
        finally { NativeLibrary.Free(module); }
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Negative_and_out_of_range_indices_fail_before_foreign_load(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"invalid.dll"),Exports,optimize);
        var toolchain=NativeToolchain.Discover();
        var cases=new List<(int Length,int Index)>();
        foreach(var n in new[]{0,7,int.MaxValue})
        foreach(var index in new[]{int.MinValue,int.MinValue+1,-1,n,int.MaxValue})cases.Add((n,index));
        for(var i=0;i<cases.Count;i++)
        {
            var (length,index)=cases[i];
            var source=$$"""
                target triple = "x86_64-pc-windows-msvc"
                declare i32 @sharpest_export_at(ptr,i32,i32)
                declare dllimport void @ExitProcess(i32) noreturn
                define void @probe() {
                  %result = call i32 @sharpest_export_at(ptr inttoptr(i64 16 to ptr),i32 {{length}},i32 {{index}})
                  call void @ExitProcess(i32 99)
                  unreachable
                }
                """;
            string obj=Path.Combine(directory.Path,$"probe-{i}.obj"),exe=Path.Combine(directory.Path,$"probe-{i}.exe");
            NativeLlvm.EmitObject(source,obj,optimize);
            var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,["/nologo","/machine:x64","/entry:probe","/subsystem:console","/nodefaultlib",$"/out:{exe}",obj,build.ObjectPath,toolchain.Kernel32Path]);
            Assert.True(link.ExitCode==0,link.StandardOutput+link.StandardError);
            Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Unary(int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Eight(int a,int b,int c,int d,int e,int f,int g,int h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int At(nint data,int length,int index);
}
