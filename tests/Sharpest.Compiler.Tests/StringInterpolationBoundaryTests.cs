using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StringInterpolationBoundaryTests
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Render(int value,int character,int present,int index);

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task All_holes_are_evaluated_before_final_utf8_validation(bool optimize)
    {
        var source=StringInterpolationCases.Source("char c=(char)0xd800; string text=$\"{c}{Later()}\";return 0;",
            "static int Later(){int[] values=new int[0];return values[0];}");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var error=Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        Assert.Contains("索引",error.Message);
        var ir=compilation.EmitLlvm();
        // Distinguish the later hole's failure from the format validation's exit code.
        var later=compilation.Hir!.Functions.Single(f=>f.Symbol.Name=="Later").Symbol;
        var start=ir.IndexOf("define internal i32 @s"+later.Id+"(",StringComparison.Ordinal);
        Assert.True(start>=0);
        var end=ir.IndexOf("\n}",start,StringComparison.Ordinal)+2;
        Assert.True(end>start);
        ir=ir[..start]+ir[start..end].Replace("@ExitProcess(i32 70)","@ExitProcess(i32 71)")+ir[end..];
        using var directory=new TestDirectory();
        var obj=Path.Combine(directory.Path,"order.obj");
        var exe=Path.Combine(directory.Path,"order.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,compilation.Lir!.LayoutTypes);
        var toolchain=NativeToolchain.Discover();
        var memory=Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib");
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,
             toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,memory]);
        Assert.Equal(0,link.ExitCode);
        Assert.Equal(71,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Native_decimal_boundaries_and_all_nonsurrogate_chars_match_complete_utf8(bool optimize)
    {
        var source=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","InterpolationKernels.sp"));
        var compilation=Compiler.Compilation.CreateLibrary(new SourceFile("interpolation.sp",source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"format.dll"),
            [new("interpolate","InterpolationKernels.Render")],optimize);
        var library=NativeLibrary.Load(build.LibraryPath);
        try
        {
            var render=Marshal.GetDelegateForFunctionPointer<Render>(NativeLibrary.GetExport(library,"interpolate"));
            var numbers=new HashSet<int>{int.MinValue,int.MaxValue,0};
            for(long scale=1;scale<=1_000_000_000;scale*=10)
                for(int delta=-1;delta<=1;delta++)
                    foreach(long value in new[]{scale+delta,-scale+delta})
                        if(value>=int.MinValue&&value<=int.MaxValue) numbers.Add((int)value);
            foreach(int value in numbers)
                foreach(int character in new[]{0,1,127,128,2047,2048,0xd7ff,0xe000,65535})
                    foreach(int flag in new[]{int.MinValue,0,1,int.MaxValue}) Check(value,character,flag);
            for(int character=0;character<=65535;character++)
                if(character is <0xd800 or >0xdfff) Check(-17,character,character&1);

            void Check(int value,int character,int flag)
            {
                var expected=Encoding.UTF8.GetBytes("<"+value.ToString(CultureInfo.InvariantCulture)+"|"+(char)character+"|"+
                    (flag!=0?"True":"False")+"|A中😀\0>");
                Assert.Equal(expected.Length,render(value,character,flag,-1));
                for(int i=0;i<expected.Length;i++)
                    if(render(value,character,flag,i)!=expected[i])
                        Assert.Fail($"Incorrect byte {i}: value={value}, char={character}, flag={flag}");
            }
        }
        finally { NativeLibrary.Free(library); }
    }

    [Theory]
    [InlineData("static ReadOnlySpan<byte> Bad(in string text)=>$\"{text}\".AsBytes();")]
    [InlineData("static ReadOnlySpan<byte> Bad()=>$\"{7}\".AsBytes();")]
    public void Result_views_cannot_escape_the_temporary_owner(string helper)
    {
        var compilation=FrontendTests.Compile(StringInterpolationCases.Source("return 0;",helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP3010");
    }

    [Fact]
    public void Both_parsers_reject_unicode_brace_escape_in_ordinary_interpolation()
    {
        var source=StringInterpolationCases.Source("string s=$\"\\u007b\";return 0;");
        Assert.Contains(CSharpSyntaxTree.ParseText(source).GetDiagnostics(),d=>d.Id=="CS8087");
        Assert.Contains(FrontendTests.Compile(source).Diagnostics,d=>d.Code=="SHP0001");
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Inferred_interpolation_includes_the_runtime_without_string_keyword_or_literal(bool optimize)
    {
        var compilation=FrontendTests.Compile("static class Program { public static int Main(){var text=$\"{7}\";return text.AsBytes()[0]-48;} }");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"inferred.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false,false)] [InlineData(true,false)]
    [InlineData(false,true)] [InlineData(true,true)]
    public async Task Overflow_precedes_allocation_and_failed_allocation_terminates(bool optimize,bool overflow)
    {
        var compilation=FrontendTests.Compile(StringInterpolationCases.Source("string a=\"A\",b=\"B\";string text=$\"{a}{b}\";return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var ir=compilation.EmitLlvm();
        const string allocate="%object = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)";
        var start=ir.IndexOf("define internal noalias ptr @sharpest_alloc_uninit",StringComparison.Ordinal);
        var end=ir.IndexOf("}",start,StringComparison.Ordinal)+1;
        var allocator=ir[start..end].Replace(allocate,"%object = inttoptr i64 0 to ptr")
            .Replace("allockind(\"alloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"","");
        Assert.Contains(allocate,ir[start..end]);
        if(overflow)
        {
            allocator=allocator.Replace("@ExitProcess(i32 70)","@ExitProcess(i32 71)");
            ir=ir.Replace("i32 1, i32 0 }","i32 2147483647, i32 0 }");
            Assert.Contains("i32 2147483647, i32 0 }",ir);
        }
        ir=ir[..start]+allocator+ir[end..];
        using var directory=new TestDirectory();
        var obj=Path.Combine(directory.Path,"panic.obj");
        var exe=Path.Combine(directory.Path,"panic.exe");
        NativeLlvm.EmitObject(ir,obj,optimize,compilation.Lir!.LayoutTypes);
        var toolchain=NativeToolchain.Discover();
        var memory=Path.Combine(Path.GetDirectoryName(toolchain.RuntimeLibraryPath)!,"libvcruntime.lib");
        var link=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/subsystem:console","/entry:sharpest_entry","/nodefaultlib",$"/out:{exe}",obj,
             toolchain.Kernel32Path,toolchain.RuntimeLibraryPath!,memory]);
        Assert.Equal(0,link.ExitCode);
        Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }
}
