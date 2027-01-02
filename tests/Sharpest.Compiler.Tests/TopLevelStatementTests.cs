using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class TopLevelStatementTests
{
    public static IEnumerable<object[]> Values()
    {
        yield return ["empty_block", "{}", 0, ""];
        yield return ["int_result", "return 42;", 42, ""];
        yield return ["void_result", "return;", 0, ""];
        yield return ["fallthrough", "int count=args.Length;", 0, ""];
        yield return ["early_return", "if(args.Length==2)return 7;return 0;", 7, ""];
        yield return ["console", "using System;Console.WriteLine(\"中😀\");", 0, "中😀\r\n"];
        yield return ["local_forward", "return Read(21);static int Read(int value)=>value*2;", 42, ""];
        yield return ["default", "return Read();static int Read(int value=7)=>value;", 7, ""];
        yield return ["const_default", "const int Number=7;return Read();static int Read(int value=Number)=>value;", 7, ""];
        yield return ["forward_const_default", "return Read();const int Number=7;static int Read(int value=Number)=>value;", 7, ""];
        yield return ["generic_local", "return Read<int>();static int Read<T>(T value=default)where T:unmanaged=>7;", 7, ""];
        yield return ["local_function_only", "int Read()=>42;", 0, ""];
        yield return ["local_return_excluded", "int Read(){return 42;}_=Read();", 0, ""];
        yield return ["lambda_return_excluded", "using System;Func<int> read=()=>{return 42;};_=read();", 0, ""];
        yield return ["partial_program", "return Read();partial class Program{static int Read()=>42;}", 42, ""];
        yield return ["named_program", "return nameof(Program)==\"Program\"?7:0;", 7, ""];
        yield return ["explicit_main_ignored", "return 7;static class Other{static int Main()=>13;}static class Extra{static int Main()=>19;}", 7, ""];
        yield return ["local_main_is_local", "return Main();int Main()=>7;", 7, ""];
        yield return ["args_values", "return args.Length==2&&args[0]==\"中😀\"&&args[1]==\"\"?7:0;", 7, ""];
        yield return ["args_moved", "string[] moved=args;return Read(moved);static int Read(string[] values)=>values.Length;", 2, ""];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Statements_match_common_csharp_entry_semantics(string name, string source, int expected, string output)
    {
        _ = name;
        string[] arguments = ["中😀", ""];
        using var csharpOutput = new StringWriter();
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, programArguments: arguments, output: csharpOutput, topLevel: true));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources(arguments);
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(output, result.StandardOutput);
        Assert.Equal(csharpOutput.ToString(), result.StandardOutput);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Using_at_top_level_keeps_normal_cleanup_order_on_return_and_fallthrough(bool early)
    {
        const string source = "using System;using R first=new(1);{using R second=new(2);if(args.Length>0)return 7;}return 0;class R:IDisposable{public int Tag;public R(int tag){Tag=tag;}public void Dispose(){Console.Write(Tag);}}";
        string[] arguments = early ? ["early"] : [];
        using var csharpOutput = new StringWriter();
        Assert.Equal(early ? 7 : 0, CSharpDifferentialTests.ExecuteCSharp(source, programArguments: arguments, output: csharpOutput, topLevel: true));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources(arguments);
        Assert.Equal(early ? 7 : 0, result.ExitCode);
        Assert.Equal("21", result.StandardOutput);
        Assert.Equal(csharpOutput.ToString(), result.StandardOutput);
        Assert.Equal(2, result.Events.Count(value => value.StartsWith("dispose:")));
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Implicit_string_arguments_load_text_operations_without_explicit_string_syntax()
    {
        var compilation = FrontendTests.Compile("return args[0].RuneCount+args[0].ByteLength;");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources(["中😀"]);
        Assert.Equal(9, result.ExitCode);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Top_level_names_are_not_visible_inside_separate_type_members()
    {
        var compilation = FrontendTests.Compile("int value=7;return Other.Read();static class Other{public static int Read()=>value;}");
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1002");
    }

    [Fact]
    public void Imports_keep_their_original_file_scope_in_multifile_projects()
    {
        var compilation = Compilation.Create(new("entry.sp", "using Alias=Models.Item;using static Models.Values;return Twice(new Alias{Value=21}.Value);"),
            new("models.sp", "namespace Models{struct Item{public int Value;}static class Values{public static int Twice(int value)=>value*2;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(42, compilation.Interpret());
        Assert.Equal("entry.sp", compilation.Hir!.EntryPoint!.Location.Path);
        Assert.Single(compilation.Hir.EntryPoint.Parameters);
    }

    [Fact]
    public void Partial_program_helpers_can_live_in_another_input_file()
    {
        var compilation = Compilation.Create(new("entry.sp", "return Read();"),
            new("helpers.sp", "partial class Program{static int Read()=>42;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(42, compilation.Interpret());
        Assert.Single(compilation.Hir!.Types, type => type.FullName == "Program");
    }

    [Theory]
    [InlineData("string[] moved=args;return args.Length;", "OWN2001")]
    [InlineData("int value;return value;", "SHP2001")]
    [InlineData(";", "SHP1001")]
    [InlineData("if(args.Length>0)return 7;", "SHP2002")]
    [InlineData("return true;", "SHP1004")]
    [InlineData("if(args.Length>0)return 1;return;", "SHP1004")]
    [InlineData("int args=1;return args;", "SHP1003")]
    [InlineData("int value=7;return Read();int Read()=>value;", "SHP3058")]
    [InlineData("using System;using R r=new();r.Dispose();return r.Value;class R:IDisposable{public int Value;public void Dispose(){}}", "OWN2001")]
    [InlineData("return 0;class Program{}", "SHP1003")]
    [InlineData("return 0;struct Program{}", "SHP1003")]
    [InlineData("return 0;namespace Program{}", "SHP1003")]
    [InlineData("class Model{}return 0;", "SHP0001")]
    [InlineData("await Read();", "SHP0002")]
    [InlineData("yield return 1;", "SHP0002")]
    public void Invalid_top_level_programs_preserve_language_and_ownership_checks(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Multiple_statement_files_and_library_statements_are_rejected()
    {
        var multiple = Compilation.Create(new("a.sp", "return 1;"), new("b.sp", "return 2;"));
        Assert.Contains(multiple.Diagnostics, diagnostic => diagnostic.Code == "SHP1001" && diagnostic.Location.Path == "b.sp");
        var library = Compilation.CreateLibrary(new SourceFile("library.sp", "return 0;"));
        Assert.Contains(library.Diagnostics, diagnostic => diagnostic.Code == "SHP1001" && diagnostic.Message.Contains("Library"));
    }

    [Fact]
    public void Source_locations_are_not_shifted_by_a_generated_wrapper()
    {
        var compilation = Compilation.Create(new SourceFile("source path/entry.sp", "using System;\n\nint value=7;\nreturn missing;"));
        var diagnostic = Assert.Single(compilation.Diagnostics);
        Assert.Equal("SHP1002", diagnostic.Code);
        Assert.Equal(new SourceLocation("source path/entry.sp", 4, 8), diagnostic.Location);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_top_level_entry_uses_arguments_output_and_scope_cleanup(bool optimize)
    {
        const string source = "using System;using R value=new();Console.WriteLine(args.Length);if(args.Length>0)return 7;return 0;class R:IDisposable{public void Dispose(){Console.Write(\"drop\");}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "top-level.exe"), optimize: optimize);
        var normal = await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10));
        Assert.Equal(0, normal.ExitCode);
        Assert.Equal("0\r\ndrop", normal.StandardOutput);
        var early = await ProcessRunner.RunAsync(build.ExecutablePath, ["中😀", ""], timeout: TimeSpan.FromSeconds(10));
        Assert.Equal(7, early.ExitCode);
        Assert.Equal("2\r\ndrop", early.StandardOutput);
    }
}
