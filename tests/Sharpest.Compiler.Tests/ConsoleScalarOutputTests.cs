using System.Globalization;
using Xunit;

namespace Sharpest.Compiler.Tests;

[Collection(nameof(ConsoleOutputCollection))]
public sealed class ConsoleScalarOutputTests
{
    public static IEnumerable<object[]> Values()
    {
        yield return ["bool", "false", "False"];
        yield return ["bool", "true", "True"];
        yield return ["sbyte", "sbyte.MinValue", "-128"];
        yield return ["byte", "byte.MaxValue", "255"];
        yield return ["short", "short.MinValue", "-32768"];
        yield return ["ushort", "ushort.MaxValue", "65535"];
        yield return ["int", "int.MinValue", "-2147483648"];
        yield return ["int", "int.MaxValue", "2147483647"];
        yield return ["int", "0", "0"];
        yield return ["uint", "uint.MaxValue", "4294967295"];
        yield return ["long", "long.MinValue", "-9223372036854775808"];
        yield return ["long", "long.MaxValue", "9223372036854775807"];
        yield return ["ulong", "ulong.MaxValue", "18446744073709551615"];
        yield return ["ulong", "0", "0"];
        yield return ["nint", "(nint)long.MinValue", "-9223372036854775808"];
        yield return ["nuint", "(nuint)ulong.MaxValue", "18446744073709551615"];
        foreach (var code in new[] { 0, 0x7f, 0x80, 0x7ff, 0x800, 0x4e2d, 0xd7ff, 0xe000, 0xffff })
            yield return ["char", "(char)" + code, ((char)code).ToString()];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Scalar_overloads_match_invariant_csharp_and_do_not_create_sharpest_strings(string type, string expression, string expected)
    {
        var source = "using System;static class Program{static int Main(){" + type + " value=" + expression + ";Console.Write(value);Console.WriteLine(value:value);return 42;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var previous = CultureInfo.CurrentCulture;
        using var csharpOutput = new StringWriter();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.Equal(42, CSharpDifferentialTests.ExecuteCSharp(source, output: csharpOutput));
        }
        finally { CultureInfo.CurrentCulture = previous; }
        var execution = compilation.InterpretWithResources();
        Assert.Equal(42, execution.ExitCode);
        Assert.Equal(expected + expected + "\r\n", execution.StandardOutput);
        Assert.Equal(csharpOutput.ToString(), execution.StandardOutput);
        Assert.Equal(0, execution.AllocationCount);
        Assert.Equal(0, execution.TotalAllocatedPayloadBytes);
        Assert.DoesNotContain(compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions), instruction => instruction is LirStringInterpolation);
    }

    [Theory] [InlineData("Console.Write(value: number++);")] [InlineData("Console.WriteLine(value: number++);")]
    public void Scalar_argument_is_evaluated_once_before_output(string call)
    {
        var source = "using System;static class Program{static int Main(){int number=7;" + call + "Console.Write(number);return number;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var output = new StringWriter();
        Assert.Equal(8, CSharpDifferentialTests.ExecuteCSharp(source, output: output));
        var execution = compilation.InterpretWithResources();
        Assert.Equal(8, execution.ExitCode);
        Assert.Equal(output.ToString(), execution.StandardOutput);
        Assert.Equal(call.Contains("WriteLine") ? "7\r\n8" : "78", execution.StandardOutput);
        Assert.Equal(0, execution.AllocationCount);
    }

    [Fact]
    public void Overloads_remain_available_as_method_groups_and_under_static_imports()
    {
        const string source = "using System;using static System.Console;using Out=System.Console;static class Program{static int Main(){Action<int> number=Out.Write;Action<char> character=Console.WriteLine;Action<bool> boolean=Write;number(-7);character('中');boolean(true);return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var output = new StringWriter();
        Assert.Equal(0, CSharpDifferentialTests.ExecuteCSharp(source, output: output));
        var execution = compilation.InterpretWithResources();
        Assert.Equal("-7中\r\nTrue", execution.StandardOutput);
        Assert.Equal(output.ToString(), execution.StandardOutput);
        Assert.Equal(0, execution.AllocationCount);
    }

    [Fact]
    public void Reference_formatting_remains_invariant_under_a_custom_host_negative_sign()
    {
        const string source = "using System;static class Program{static int Main(){Console.Write(-17);return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var previous = CultureInfo.CurrentCulture;
        try
        {
            var custom = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            custom.NumberFormat.NegativeSign = "minus";
            CultureInfo.CurrentCulture = custom;
            Assert.Equal("-17", compilation.InterpretWithResources().StandardOutput);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory] [InlineData(0xd800)] [InlineData(0xdfff)]
    public void Unpaired_surrogate_char_is_rejected_without_emitting_a_replacement(int code)
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){Console.Write((char)" + code + ");}}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var interpreter = new Interpreter(compilation.Hir!);
        Assert.Throws<SharpestPanicException>(() => interpreter.Run());
        Assert.Empty(interpreter.StandardOutput);
    }

    [Theory]
    [InlineData("float value=1;Console.Write(value);")]
    [InlineData("double value=1;Console.WriteLine(value);")]
    [InlineData("int value=1;Console.Write(in value);")]
    [InlineData("bool value=true;Console.Write(ref value);")]
    [InlineData("Console.Write(1,2);")]
    [InlineData("Console.Write(other:1);")]
    public void Unsupported_shapes_are_diagnosed(string body)
    {
        var compilation = FrontendTests.Compile("using System;static class Program{static void Main(){" + body + "}}");
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    private const string NativeSource = """
        using System;
        static class Program
        {
            static void Dump(int signed, uint unsigned, long wide, ulong wideUnsigned, bool flag, char character)
            {
                Console.Write(signed); Console.Write('|');
                Console.Write(unsigned); Console.Write('|');
                Console.Write(wide); Console.Write('|');
                Console.Write(wideUnsigned); Console.Write('|');
                Console.Write(flag); Console.Write('|');
                Console.WriteLine(character);
            }
            static int Main(string[] args)
            {
                if (args.Length == 1) { Console.Write((char)0xd800); return 1; }
                if (args.Length == 2) { Console.WriteLine((char)0xdfff); return 1; }
                int adjustment = args.Length;
                Dump(int.MinValue + adjustment, uint.MaxValue - (uint)adjustment, long.MinValue + adjustment, ulong.MaxValue - (ulong)adjustment, true, '中');
                Dump(int.MaxValue, 0u, long.MaxValue, 0ul, false, '\0');
                Dump(-1, 1u, -1l, 1ul, true, (char)0x80);
                Dump(0, 10u, 0l, 10ul, false, (char)0x800);
                Dump(-10, 999999999u, -10l, 9999999999999999999ul, true, (char)0xffff);
                int count=0;
                for(int index=0;index<4;index++)Console.Write(count++);
                Console.WriteLine();
                Console.Write((nint)long.MinValue); Console.Write('|');
                Console.WriteLine((nuint)ulong.MaxValue);
                return count;
            }
        }
        """;

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_scalar_values_and_surrogate_failures_match_the_reference(bool optimize)
    {
        var compilation = FrontendTests.Compile(NativeSource);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var reference = compilation.InterpretWithResources();
        Assert.Equal(4, reference.ExitCode);
        Assert.Equal(0, reference.AllocationCount);
        Assert.Contains("-2147483648|4294967295|-9223372036854775808|18446744073709551615|True|中\r\n", reference.StandardOutput);
        using var output = new StringWriter();
        Assert.Equal(4, CSharpDifferentialTests.ExecuteCSharp(NativeSource, programArguments: [], output: output));
        Assert.Equal(output.ToString(), reference.StandardOutput);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "scalars.exe"), optimize);
        var execution = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10));
        Assert.Equal(4, execution.ExitCode);
        Assert.Equal(reference.StandardOutput, execution.StandardOutput);
        Assert.Empty(execution.StandardError);
        foreach (var arguments in new[] { new[] { "high" }, new[] { "low", "surrogate" } })
        {
            var panic = await ProcessRunner.RunAsync(build.ExecutablePath, arguments, TimeSpan.FromSeconds(10));
            Assert.Equal(70, panic.ExitCode);
            Assert.Empty(panic.StandardOutput);
            Assert.Empty(panic.StandardError);
        }
    }
}
