using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CharExportTests
{
    [Theory]
    [InlineData("char","public static int Run(char value)=>value;")]
    [InlineData("out char","public static int Run(out char value) { value='A'; return 0; }")]
    [InlineData("Span<char>","public static int Run(Span<char> value)=>value.Length;")]
    [InlineData("char[]","public static int Run(char[] value)=>value.Length;")]
    [InlineData("char return","public static char Run()=> 'A';")]
    public void Unsupported_foreign_char_forms_remain_rejected(string name,string source)
    {
        _=name;
        var compilation=Compilation.CreateLibrary(new SourceFile("invalid.sp","using System; static class Api { "+source+" }"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<ArgumentException>(()=>compilation.EmitLibraryLlvm([new("run","Api.Run")]));
    }

    [Fact]
    public void Mixed_descriptor_checks_precede_source_body_and_copyout()
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("api.sp","""
            using System;
            static class Api {
                public static int Run(ReadOnlySpan<char> a,int seed,ReadOnlySpan<byte> b,out int output,ReadOnlySpan<char> c) {
                    output=a[0]+b[0]+c[0]; return seed;
                }
            }
            """));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        string ir=compilation.EmitLibraryLlvm([new("run","Api.Run")]);
        string wrapper=ir[ir.IndexOf("define i32 @sharpest_export_run",StringComparison.Ordinal)..];
        Assert.Contains("and i64 %a0_address, 1",wrapper);
        Assert.Contains("and i64 %a4_address, 1",wrapper);
        Assert.Contains("and i64 %a3_address, 3",wrapper);
        Assert.Contains("icmp slt i32 %a2_length, 0",wrapper);
        Assert.DoesNotContain("noalias",wrapper);
        Assert.True(wrapper.IndexOf("%a4_shapeinvalid",StringComparison.Ordinal)<wrapper.IndexOf("label %invalid, label %valid",StringComparison.Ordinal));
    }

    public static IEnumerable<object[]> InvalidCases() =>
        Enumerable.Range(0,8).SelectMany(kind=>new[]{new object[]{false,kind},new object[]{true,kind}});

    [WindowsTheory]
    [MemberData(nameof(InvalidCases))]
    public async Task Invalid_descriptor_aborts_before_either_input_is_read(bool optimize,int kind)
    {
        var compilation=Compilation.CreateLibrary(new SourceFile("api.sp","""
            using System;
            static class Api { public static int Run(ReadOnlySpan<char> a,ReadOnlySpan<char> b)=>a[0]+b[0]; }
            """));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildLibraryAsync(compilation,Path.Combine(directory.Path,"invalid.dll"),[new("run","Api.Run")],optimize);
        string pointer=kind%4==0?"null":kind%4==1?"inttoptr(i64 2 to ptr)":"inttoptr(i64 1 to ptr)";
        int length=kind%4==0?1:kind%4==1?-1:kind%4==2?1:0;
        string bad=$"ptr {pointer}, i32 {length}",unreadable="ptr inttoptr(i64 2 to ptr), i32 1";
        string driver=$$"""
            target triple = "x86_64-pc-windows-msvc"
            declare i32 @sharpest_export_run(ptr,i32,ptr,i32)
            declare dllimport void @ExitProcess(i32) noreturn
            define void @ffi_probe() {
              %result=call i32 @sharpest_export_run({{(kind<4?bad:unreadable)}},{{(kind<4?unreadable:bad)}})
              call void @ExitProcess(i32 99)
              unreachable
            }
            """;
        string obj=Path.Combine(directory.Path,"driver.obj"),exe=Path.Combine(directory.Path,"driver.exe");
        NativeLlvm.EmitObject(driver,obj,optimize);
        var toolchain=NativeToolchain.Discover();
        var linked=await ProcessRunner.RunAsync(toolchain.LinkerPath,
            ["/nologo","/machine:x64","/entry:ffi_probe","/subsystem:console","/nodefaultlib",$"/out:{exe}",obj,build.ObjectPath,toolchain.Kernel32Path]);
        Assert.True(linked.ExitCode==0,linked.StandardOutput+linked.StandardError);
        Assert.Equal(70,(await ProcessRunner.RunAsync(exe,[])).ExitCode);
    }
}
