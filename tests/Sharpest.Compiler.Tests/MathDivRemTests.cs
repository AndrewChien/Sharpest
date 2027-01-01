using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MathDivRemTests
{
    private const string Tags = "static int Tag((byte,byte) value)=>1;static int Tag((sbyte,sbyte) value)=>2;" +
        "static int Tag((short,short) value)=>3;static int Tag((ushort,ushort) value)=>4;static int Tag((int,int) value)=>5;";
    private static string Source(string body, string helpers = "", string imports = "using System;") =>
        imports + "static class Program{static int Main(){" + body + "}" + Tags + helpers + "}";

    private static bool CSharpAccepts(string source) => !CSharpCompilation.Create("DivRemReference",
        [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
        .GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    public static IEnumerable<object[]> Values()
    {
        var types = new[] { ("byte", 1, 0, 255), ("sbyte", 2, -128, 127), ("short", 3, -32768, 32767),
            ("ushort", 4, 0, 65535), ("int", 5, int.MinValue, int.MaxValue) };
        foreach (var (type, tag, minimum, maximum) in types)
        {
            var pairs = new List<(int Left, int Right)> { (23, 7), (0, 1), (maximum, 1), (maximum, maximum), (3, maximum) };
            if (minimum < 0)
            {
                pairs.AddRange([(-23, 7), (23, -7), (-23, -7), (minimum, 1)]);
                if (type != "int") pairs.Add((minimum, -1));
            }
            foreach (var (left, right) in pairs)
            {
                int quotient = left / right, remainder = left % right;
                if (type == "sbyte") quotient = unchecked((sbyte)quotient);
                if (type == "short") quotient = unchecked((short)quotient);
                yield return [$"{type}_{left}_{right}", Source(
                    $"{type} left=({type})({left}),right=({type})({right});var value=Math.DivRem(left,right);" +
                    $"return Tag(value)=={tag}&&value.Quotient=={quotient}&&value.Remainder=={remainder}?7:0;"), 0];
            }
        }
        yield return ["old_out", Source("int remainder=99;int quotient=Math.DivRem(-23,7,out remainder);return quotient==-3&&remainder==-2?7:0;"), 0];
        yield return ["out_var", Source("int quotient=Math.DivRem(23,7,out var remainder);return quotient+remainder+2;"), 0];
        yield return ["out_discard", Source("return Math.DivRem(49,7,out _);"), 0];
        yield return ["out_element", Source("int[] values=[99];int quotient=Math.DivRem(23,7,out values[0]);return quotient+values[0]+2;"), 1];
        yield return ["named_out_order", Source(
            "int trace=0;int quotient=Math.DivRem(b:Mark(ref trace,2),result:out var remainder,a:Mark(ref trace,1));return trace==21?quotient+remainder+2:0;",
            "static int Mark(ref int trace,int value){trace=trace*10+value;return value==2?7:23;}"), 0];
        yield return ["tuple_deconstruct", Source("var(q,r)=Math.DivRem(23,7);return q+r+2;"), 0];
        yield return ["tuple_named_order", Source(
            "int trace=0;var value=Math.DivRem(right:Mark(ref trace,2),left:Mark(ref trace,1));return trace==21?value.Quotient+value.Remainder+2:0;",
            "static int Mark(ref int trace,int value){trace=trace*10+value;return value==2?7:23;}"), 0];
        yield return ["method_groups", Source(
            "Func<int,int,(int Quotient,int Remainder)> tuple=Math.DivRem;Divide output=Math.DivRem;" +
            "var value=tuple(23,7);int q=output(23,7,out int r);return value.Quotient==q&&value.Remainder==r?q+r+2:0;",
            "delegate int Divide(int a,int b,out int result);"), 0];
        yield return ["static_import", Source("var value=DivRem(23,7);return value.Quotient+value.Remainder+2;", imports: "using static System.Math;"), 0];
        yield return ["type_alias", Source("var value=M.DivRem(23,7);return value.Quotient+value.Remainder+2;", imports: "using M=System.Math;"), 0];
        yield return ["global_qualified", Source("var value=global::System.Math.DivRem(23,7);return value.Quotient+value.Remainder+2;", imports: ""), 0];
        yield return ["unchecked_narrow_caller", Source("sbyte left=-128,right=-1;var value=checked(Math.DivRem(left,right));return value.Quotient==-128&&value.Remainder==0?7:0;"), 0];
        yield return ["unsigned_char_promotion", Source("char left=(char)23,right=(char)7;var value=Math.DivRem(left,right);return Tag(value)==4&&value.Quotient==3&&value.Remainder==2?7:0;"), 0];
        yield return ["mixed_promotion", Source("sbyte left=-23;byte right=7;var value=Math.DivRem(left,right);return Tag(value)==3&&value.Quotient==-3&&value.Remainder==-2?7:0;"), 0];
        yield return ["single_evaluation", Source("int left=23,right=7;var value=Math.DivRem(left++,right++);return left==24&&right==8?value.Quotient+value.Remainder+2:0;"), 0];
    }

    [Theory] [MemberData(nameof(Values))]
    public void Quotients_remainders_and_result_types_match_fixed_csharp(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int value=23;int quotient=Math.DivRem(value,7,out value);return quotient+value+2;")]
    [InlineData("int value=7;int quotient=Math.DivRem(23,value,out value);return quotient+value+2;")]
    public void Output_can_replace_an_input_after_argument_snapshots(string body)
    {
        var source = Source(body);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Tuple_results_are_inline_copy_values_with_exact_element_widths()
    {
        var compilation = FrontendTests.Compile(Source("var value=Math.DivRem(23,7);return value.Quotient+value.Remainder+2;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var methods = compilation.Hir!.Functions.Where(function => function.Symbol.Container == "System.Math" &&
            function.Symbol.SourceName == "DivRem" && function.Symbol.Parameters.Count == 2).ToArray();
        Assert.Equal(8, methods.Length);
        foreach (var method in methods)
        {
            var tuple = Assert.IsType<NamedTypeSymbol>(method.Symbol.ReturnType);
            Assert.True(tuple.IsTuple && tuple.IsCopy);
            Assert.Equal(new string?[] { "Quotient", "Remainder" }, tuple.TupleNames);
            var element = method.Symbol.Parameters[0].Type;
            Assert.All(tuple.Fields, field => Assert.Same(element, field.Type));
            var width = TargetLayout.Get(element).Size;
            var layout = TargetLayout.Get(tuple);
            Assert.Equal(width * 2, layout.Size);
            Assert.Equal(width, layout.Alignment);
            Assert.Equal(new[] { 0, width }, layout.Fields.Select(field => field.Offset));
        }
    }

    [Theory]
    [InlineData("byte", false, "0", "DivideByZeroException")]
    [InlineData("sbyte", false, "0", "DivideByZeroException")]
    [InlineData("short", false, "0", "DivideByZeroException")]
    [InlineData("ushort", false, "0", "DivideByZeroException")]
    [InlineData("int", false, "0", "DivideByZeroException")]
    [InlineData("int", true, "0", "DivideByZeroException")]
    [InlineData("int", false, "-1", "OverflowException")]
    [InlineData("int", true, "-1", "OverflowException")]
    public void Invalid_divisions_panic_in_both_call_forms(string type, bool output, string divisor, string exception)
    {
        var expression = output ? "return Math.DivRem(left,right,out int remainder);" : "return Math.DivRem(left,right).Remainder;";
        var source = Source($"{type} left={type}.MinValue,right=({type})({divisor});unchecked{{{expression}}}");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.Equal(exception, (error is TargetInvocationException invocation ? invocation.InnerException : error)!.GetType().Name);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("return Math.DivRem(23,7);")]
    [InlineData("var value=Math.DivRem(23,7);return value.result;")]
    [InlineData("return Math.DivRem(23,7,result:3);")]
    [InlineData("return Math.DivRem(a:23,b:7).Quotient;")]
    [InlineData("short remainder;return Math.DivRem(23,7,out remainder);")]
    [InlineData("int remainder;return Math.DivRem(23,7,ref remainder);")]
    [InlineData("int remainder;Math.DivRem(23,7,remainder);return 0;")]
    [InlineData("var value=Math.DivRem<int>(23,7);return value.Quotient;")]
    [InlineData("var value=Math.DivRem(true,false);return 0;")]
    [InlineData("int remainder;bool skip=true;if(skip||Math.DivRem(23,7,out remainder)>0)return remainder;return 0;")]
    public void Invalid_names_output_modes_types_and_skipped_outputs_are_rejected(string body)
    {
        var source = Source(body);
        Assert.False(CSharpAccepts(source));
        Assert.False(FrontendTests.Compile(source).Success);
    }

    [WindowsTheory]
    [InlineData("normal", 0)] [InlineData("zero", 70)] [InlineData("overflow", 70)]
    public async Task Native_divrem_preserves_results_or_panics(string mode, int expected)
    {
        var body = mode switch
        {
            "zero" => "int left=23,right=0;return Math.DivRem(left,right,out int remainder);",
            "overflow" => "int left=int.MinValue,right=-1;return Math.DivRem(left,right).Remainder;",
            _ => "short left=-32768,right=-1;var narrow=Math.DivRem(left,right);int quotient=Math.DivRem(-23,7,out int remainder);" +
                 "var pair=Math.DivRem(23,7);return narrow.Quotient==-32768&&narrow.Remainder==0&&quotient==-3&&remainder==-2&&pair.Quotient==3&&pair.Remainder==2?0:1;"
        };
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "divrem.exe"), optimize: true);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(built.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
