using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CommandLineTests
{
    internal static readonly string[] Arguments = ["", "a b", "a\"b", @"C:\space dir\", @"\\server\share\a\", "中😀", "--timings", "--profile", "--", "\t"];
    internal const string Source = """
        static class Program
        {
            static int Main(string[] args)
            {
                if (args.Length == 0) return 9;
                if (args.Length == 1) return args[0] == "" ? 7 : 8;
                if (args.Length != 10) return 1;
                if (args[0] != "" || args[1] != "a b" || args[2] != "a\"b") return 2;
                if (args[3] != @"C:\space dir\" || args[4] != @"\\server\share\a\") return 3;
                if (args[5] != "中😀" || args[6] != "--timings" || args[7] != "--profile") return 4;
                if (args[8] != "--" || args[9] != "\t") return 5;
                return 42;
            }
        }
        """;

    [Theory]
    [InlineData("int", false, 9)] [InlineData("int", true, 2)]
    [InlineData("void", false, 0)] [InlineData("void", true, 0)]
    public void Entry_accepts_int_or_void_and_empty_or_supplied_arguments(string result, bool supplied, int expected)
    {
        var body = result == "int" ? "return args.Length == 0 ? 9 : args.Length;" : "int length=args.Length;";
        var compilation = FrontendTests.Compile($"static class Program{{static {result} Main(string[] args){{{body}}}}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = supplied ? compilation.InterpretWithResources(["one", "two"]) : compilation.InterpretWithResources();
        Assert.Equal(expected, execution.ExitCode);
        Assert.Equal(execution.AllocationCount, execution.DropCount);
        if (!supplied) Assert.Equal(0, execution.AllocationCount);
    }

    [Fact]
    public void Parameter_alias_and_private_entry_use_the_same_array_type()
    {
        var compilation = FrontendTests.Compile("using Text=string;static class Program{private static int Main(Text[] input)=>input.Length;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(2, compilation.Interpret(["a", "b"]));
    }

    [Theory]
    [InlineData("in string[] args")] [InlineData("ref string[] args")] [InlineData("out string[] args")]
    [InlineData("int[] args")] [InlineData("string args")] [InlineData("string[][] args")]
    [InlineData("string[] args, int count")]
    public void Invalid_entry_parameters_are_rejected(string parameters)
    {
        var compilation = FrontendTests.Compile($"static class Program{{static int Main({parameters})=>0;}}");
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1001");
    }

    [Theory]
    [InlineData("static class A{static int Main()=>0;static int Main(string[] args)=>0;}")]
    [InlineData("static class A{static int Main(string[] args)=>0;}static class B{static void Main(string[] args){}}")]
    [InlineData("class A{int Main(string[] args)=>0;}")]
    [InlineData("static class A{static long Main(string[] args)=>0;}")]
    [InlineData("static class A{static int Main<T>(string[] args)=>0;}")]
    [InlineData("static class A<T>{static int Main(string[] args)=>0;}")]
    [InlineData("class A<T>{public static int Main(string[] args)=>0;}static class Use{static int F(A<int> value)=>0;}")]
    public void Entry_must_be_unique_static_nongeneric_and_have_a_supported_result(string source)
    {
        Assert.Contains(FrontendTests.Compile(source).Diagnostics, d => d.Code == "SHP1001");
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Unused_generic_main_does_not_hide_the_actual_entry(bool instantiate)
    {
        var member = instantiate ? "static int Use(A<int> value)=>0;" : "";
        var compilation = FrontendTests.Compile("class A<T>{public static int Main(string[] args)=>0;}static class Program{static int Main()=>42;" + member + "}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(42, compilation.Interpret(["ignored"]));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void No_parameter_entry_keeps_existing_behavior_and_ignores_program_arguments(bool returnsVoid)
    {
        var compilation = FrontendTests.Compile(returnsVoid ? "static class Program{static void Main(){}}" : "static class Program{static int Main()=>42;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources(Arguments);
        Assert.Equal(returnsVoid ? 0 : 42, execution.ExitCode);
        Assert.Equal(0, execution.AllocationCount);
        Assert.DoesNotContain("CommandLineToArgvW", compilation.EmitLlvm());
        Assert.DoesNotContain("WideCharToMultiByte", compilation.EmitLlvm());
    }

    [Fact]
    public void Reference_arguments_match_common_csharp_values_and_exact_utf8_payload()
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(42, CSharpDifferentialTests.ExecuteCSharp(Source, programArguments: Arguments));
        var execution = compilation.InterpretWithResources(Arguments);
        Assert.Equal(42, execution.ExitCode);
        Assert.Equal(Arguments.Count(a => a.Length != 0) + 1, execution.AllocationCount);
        Assert.Equal(execution.AllocationCount, execution.DropCount);
        Assert.Equal(16L * Arguments.Length + Arguments.Sum(a => System.Text.Encoding.UTF8.GetByteCount(a)), execution.TotalAllocatedPayloadBytes);
        var ir = compilation.EmitLlvm();
        Assert.Contains("@LocalFree(ptr %argv)", ir);
        Assert.Contains("@WideCharToMultiByte(i32 65001, i32 128", ir);
    }

    [Fact]
    public void Input_array_can_be_replaced_and_moved_with_ordinary_cleanup()
    {
        var compilation = FrontendTests.Compile("static class Program{static int Read(string[] values)=>values[0].ByteLength+values[1].ByteLength;static int Main(string[] args){args[0]=\"fixed\";string[] moved=args;return Read(moved);}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources(["abc", "😀"]);
        Assert.Equal(9, execution.ExitCode);
        Assert.Equal(3, execution.AllocationCount);
        Assert.Equal(3, execution.DropCount);
        Assert.Equal(39, execution.TotalAllocatedPayloadBytes);
    }

    [Fact]
    public void Input_owner_cannot_be_used_after_moving()
    {
        var compilation = FrontendTests.Compile("static class Program{static int Main(string[] args){string[] moved=args;return args.Length+moved.Length;}}");
        Assert.Contains(compilation.Diagnostics, d => d.Code == "OWN2001");
    }

    [Theory] [InlineData(0xD800)] [InlineData(0xDC00)]
    public void Reference_rejects_unpaired_utf16_surrogates(int codeUnit)
    {
        var compilation = FrontendTests.Compile("static class Program{static int Main(string[] args)=>args.Length;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var interpreter = new Interpreter(compilation.Hir!);
        var invalid = new string((char)codeUnit, 1);
        Assert.Throws<SharpestPanicException>(() => interpreter.RunWithResources(["valid", invalid]));
        var recovered = interpreter.RunWithResources([]);
        Assert.Equal(0, recovered.ExitCode);
        Assert.Equal(1, recovered.AllocationCount);
        Assert.Equal(1, recovered.DropCount);
    }

    [Fact]
    public void Library_does_not_emit_executable_argument_runtime()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("api.sp", "static class Api{public static int Add(int x,int y)=>x+y;static int Main(string[] args)=>args.Length;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("add", "Api.Add")]);
        Assert.DoesNotContain("CommandLineToArgvW", ir);
        Assert.DoesNotContain("sharpest_entry", ir);
        Assert.Throws<InvalidOperationException>(() => compilation.Interpret(Arguments));
    }

    [Theory] [InlineData(1)] [InlineData(3)]
    public void Empty_arguments_allocate_only_the_nonempty_array(int count)
    {
        var compilation = FrontendTests.Compile("static class Program{static int Main(string[] args)=>args.Length;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var execution = compilation.InterpretWithResources(Enumerable.Repeat("", count).ToArray());
        Assert.Equal(count, execution.ExitCode);
        Assert.Equal(1, execution.AllocationCount);
        Assert.Equal(1, execution.DropCount);
        Assert.Equal(16L * count, execution.TotalAllocatedPayloadBytes);
    }

    [WindowsTheory] [InlineData("void")]
    public async Task Native_void_entry_receives_arguments_and_returns_zero(string resultType)
    {
        var compilation = FrontendTests.Compile($$"""
            static class Program
            {
                static {{resultType}} Main(string[] args)
                {
                    if (args.Length != 1 || args[0] != "中😀")
                    {
                        int zero = args.Length - args.Length;
                        int failure = 1 / zero;
                    }
                }
            }
            """);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "void.exe"), optimize: true);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, ["中😀"], TimeSpan.FromSeconds(10))).ExitCode);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_reads_real_process_arguments_including_windows_quoting_and_unicode(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "带 空格.exe"), optimize);
        foreach (var (arguments, expected) in new (string[], int)[] { ([], 9), ([""], 7), (Arguments, 42), (["\uD800"], 70) })
        {
            var execution = await ProcessRunner.RunAsync(build.ExecutablePath, arguments, TimeSpan.FromSeconds(10));
            Assert.Equal(expected, execution.ExitCode);
            Assert.Empty(execution.StandardOutput);
            Assert.Empty(execution.StandardError);
        }
    }
}
