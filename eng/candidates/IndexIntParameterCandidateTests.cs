using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

// Copied into an isolated compiler checkout, never included in production tests.
public sealed class IndexIntParameterCandidateTests
{
    private const string Source = """
        using System;
        using System.Runtime.CompilerServices;
        struct Reader {
            public int Bias;
            public int Read(ReadOnlySpan<char> s,int index) => s[index]+Bias;
        }
        public static class Api {
            static int Array(int[] s,int index) => s[index];
            static int Write(Span<int> s,int index) { s[index]=7;return s[index]; }
            static int ByRef(ReadOnlySpan<char> s,ref int index) => s[index];
            static int ByIn(ReadOnlySpan<char> s,in int index) => s[index];
            static int Derived(ReadOnlySpan<char> s,int index) => s[index+1];
            static int FromEnd(ReadOnlySpan<char> s,int index) => s[^index];
            static int LocalCopy(ReadOnlySpan<char> s,int index) { int copy=index;return s[copy]; }
            [MethodImpl(MethodImplOptions.NoInlining)]
            static int NoIndex(int index) => index+1;
            [MethodImpl(MethodImplOptions.NoInlining)]
            static int Recur(ReadOnlySpan<char> s,int index,int depth) {
                int original=index; index&=3; int value=s[index];
                if(depth==0)return original^value;
                return Recur(s,original*31+1,depth-1)^value;
            }
            static int Change(ReadOnlySpan<char> s,int index,ref int target,out int copy) {
                int original=index;index&=3;target+=original;copy=original;
                return ((original*31)^(original>>17))+original/3-original%7+s[index];
            }
            public static int Run(ReadOnlySpan<char> s,int x) {
                int target=x;int copy;int value=Change(s,x,ref target,out copy);
                return Recur(s,x,5)^target^copy^value;
            }
            public static int Mask(ReadOnlySpan<char> s,int index) {
                int original=index;index&=3;return (original>>3)^s[index];
            }
            [MethodImpl(MethodImplOptions.NoInlining)]
            public static int Eight(ReadOnlySpan<char> s,int a,int b,int c,int d,int e,int f,int g,int h) {
                int original=(a+b*3)^(c-d*7)^(e+f*11)^(g-h*17);
                a&=3;b&=3;c&=3;d&=3;e&=3;f&=3;g&=3;h&=3;
                return original^(s[a]+s[b]*3+s[c]*5+s[d]*7+s[e]*11+s[f]*13+s[g]*17+s[h]*19);
            }
            public static int At(ReadOnlySpan<char> s,int index) => s[index];
            public static int Blend(ReadOnlySpan<char> s,int a,int b,int c,int d,int e,int f,int g,int h) => Eight(s,a,b,c,d,e,f,g,h);
            public static int Instance(ReadOnlySpan<char> s,int index) {
                Reader reader=new(){Bias=17};return reader.Read(s,index);
            }
        }
        """;

    private static readonly NativeExport[] Exports =
        [new("run","Api.Run"),new("mask","Api.Mask"),new("eight","Api.Eight"),new("blend","Api.Blend"),new("at","Api.At"),new("instance","Api.Instance")];

    private static Compilation Compile()
    {
        var c=Compilation.CreateLibrary(new SourceFile("index-int.sp",Source));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        return c;
    }

    [Theory]
    [InlineData("Array","1")] [InlineData("Write","1")] [InlineData("ByRef","")]
    [InlineData("ByIn","")] [InlineData("Derived","")] [InlineData("FromEnd","")] [InlineData("LocalCopy","")]
    [InlineData("NoIndex","")] [InlineData("Recur","1")] [InlineData("Change","1")]
    [InlineData("Run","")] [InlineData("Mask","1")] [InlineData("Eight","1,2,3,4,5,6,7,8")]
    [InlineData("At","1")] [InlineData("Read","2")]
    public void Selects_only_direct_value_int_indices_including_receiver_offset(string name,string expected)
    {
        var c=Compile();var ir=c.EmitLibraryLlvm(Exports);
        var f=Assert.Single(c.Lir!.Functions,f=>f.Symbol.Name==name);
        var header=Assert.Single(ir.Split('\n'),line=>line.StartsWith("define internal ")&&line.Contains($"@s{f.Symbol.Id}("));
        var selected=expected.Length==0?[]:expected.Split(',').Select(int.Parse).ToArray();
        for(var i=0;i<f.Symbol.Parameters.Count;i++)
        {
            var wide=$"i64 range(i64 0, 4294967296) %a{i}";
            if(selected.Contains(i))Assert.Contains(wide,header);
            else Assert.DoesNotContain(wide,header);
        }
        Assert.Contains("define i32 @sharpest_export_mask(ptr %a0_data, i32 %a0_length, i32 %a1)",ir);
        Assert.Contains("define i32 @sharpest_export_at(ptr %a0_data, i32 %a0_length, i32 %a1)",ir);
        Assert.Contains("noinline",Assert.Single(ir.Split('\n'),line=>line.StartsWith("define internal ")&&line.Contains($"@s{c.Lir.Functions.Single(f=>f.Symbol.Name=="NoIndex").Symbol.Id}(")));
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Selected_indices_preserve_int_bits_reassignment_recursion_refs_and_stack_arguments(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"bits.dll"),Exports,optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        var units=new char[]{'\0','\ud800','\udfff','\uffff'};
        var pin=GCHandle.Alloc(units,GCHandleType.Pinned);
        try
        {
            var run=Marshal.GetDelegateForFunctionPointer<At>(NativeLibrary.GetExport(module,"run"));
            var mask=Marshal.GetDelegateForFunctionPointer<At>(NativeLibrary.GetExport(module,"mask"));
            var eight=Marshal.GetDelegateForFunctionPointer<Eight>(NativeLibrary.GetExport(module,"eight"));
            var blend=Marshal.GetDelegateForFunctionPointer<Eight>(NativeLibrary.GetExport(module,"blend"));
            var values=new List<int>{int.MinValue,int.MinValue+1,-65536,-32769,-32768,-1,0,1,7,32767,32768,65535,65536,int.MaxValue-1,int.MaxValue};
            uint bits=0x9E3779B9;
            for(var i=0;i<4096;i++){bits=unchecked(bits*1664525+1013904223);values.Add(unchecked((int)bits));}
            int Recur(int x,int depth)=>depth==0?x^units[x&3]:Recur(unchecked(x*31+1),depth-1)^units[x&3];
            foreach(var x in values)
            {
                var scalar=unchecked(((x*31)^(x>>17))+x/3-x%7+units[x&3]);
                Assert.Equal(unchecked(Recur(x,5)^(x+x)^x^scalar),run(pin.AddrOfPinnedObject(),4,x));
                Assert.Equal((x>>3)^units[x&3],mask(pin.AddrOfPinnedObject(),4,x));
                int a=x,b=~x,c=int.MinValue,d=-17,e=int.MaxValue,f=65535,g=-1,h=unchecked(x+1);
                var wanted=unchecked(((a+b*3)^(c-d*7)^(e+f*11)^(g-h*17))^
                    (units[a&3]+units[b&3]*3+units[c&3]*5+units[d&3]*7+units[e&3]*11+units[f&3]*13+units[g&3]*17+units[h&3]*19));
                Assert.Equal(wanted,eight(pin.AddrOfPinnedObject(),4,a,b,c,d,e,f,g,h));
                Assert.Equal(wanted,blend(pin.AddrOfPinnedObject(),4,a,b,c,d,e,f,g,h));
            }
        }
        finally{pin.Free();NativeLibrary.Free(module);}
        Assert.Equal(new char[]{'\0','\ud800','\udfff','\uffff'},units);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Direct_reader_and_instance_receiver_preserve_every_utf16_unit(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"reader.dll"),Exports,optimize);
        var module=NativeLibrary.Load(build.LibraryPath);
        var units=Enumerable.Range(0,65544).Select(i=>(char)(i-4)).ToArray();
        var pin=GCHandle.Alloc(units,GCHandleType.Pinned);
        try
        {
            foreach(var name in new[]{"at","instance"})
            {
                var at=Marshal.GetDelegateForFunctionPointer<At>(NativeLibrary.GetExport(module,name));
                var bias=name=="instance"?17:0;
                for(var i=0;i<65536;i++)Assert.Equal(i+bias,at(pin.AddrOfPinnedObject()+8,65536,i));
                for(var i=0;i<7;i++)Assert.Equal(i+257+bias,at(pin.AddrOfPinnedObject()+8+514,7,i));
            }
        }
        finally{pin.Free();NativeLibrary.Free(module);}
        Assert.Equal(Enumerable.Range(0,65544).Select(i=>(char)(i-4)),units);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Invalid_indices_panic_before_foreign_load(bool optimize)
    {
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(Compile(),Path.Combine(directory.Path,"invalid.dll"),Exports,optimize);
        var tools=NativeToolchain.Discover();var number=0;
        foreach(var length in new[]{0,7,int.MaxValue})
        foreach(var index in new[]{int.MinValue,int.MinValue+1,-1,length,int.MaxValue})
        {
            var ir=$$"""
                target triple = "x86_64-pc-windows-msvc"
                declare i32 @sharpest_export_at(ptr,i32,i32)
                declare dllimport void @ExitProcess(i32) noreturn
                define void @probe() {
                  %result = call i32 @sharpest_export_at(ptr inttoptr(i64 16 to ptr),i32 {{length}},i32 {{index}})
                  call void @ExitProcess(i32 99)
                  unreachable
                }
                """;
            string obj=Path.Combine(directory.Path,$"probe-{number}.obj"),exe=Path.Combine(directory.Path,$"probe-{number++}.exe");
            NativeLlvm.EmitObject(ir,obj,optimize);
            var linked=await ProcessRunner.RunAsync(tools.LinkerPath,["/nologo","/machine:x64","/entry:probe","/subsystem:console","/nodefaultlib",$"/out:{exe}",obj,build.ObjectPath,tools.Kernel32Path]);
            Assert.Equal(0,linked.ExitCode);Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int At(nint data,int length,int index);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Eight(nint data,int length,int a,int b,int c,int d,int e,int f,int g,int h);
}
