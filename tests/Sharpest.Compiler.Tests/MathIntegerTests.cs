using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MathIntegerTests
{
    private const string Tags = "static int Tag(byte value)=>1;static int Tag(sbyte value)=>2;static int Tag(short value)=>3;" +
        "static int Tag(ushort value)=>4;static int Tag(int value)=>5;static int Tag(char value)=>6;";
    private static string Source(string body, string helpers = "", string imports = "using System;") =>
        imports + "static class Program{static int Main(){" + body + "}" + Tags + helpers + "}";

    private static bool CSharpAccepts(string source) => !CSharpCompilation.Create("MathIntegerReference",
        [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
        .GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    public static IEnumerable<object[]> Shared()
    {
        foreach (var left in new[] { "byte", "sbyte", "short", "ushort", "int", "char" })
        foreach (var right in new[] { "byte", "sbyte", "short", "ushort", "int", "char" })
        foreach (var operation in new[] { "Min", "Max" })
            yield return [$"{operation}_{left}_{right}", Source(
                $"{left} left=({left})3;{right} right=({right})7;return Tag(Math.{operation}(left,right))*10+Math.{operation}(left,right);")];
        foreach (var type in new[] { "sbyte", "short", "int" })
        foreach (var value in new[] { "-7", "0", "7" })
            yield return [$"Abs_{type}_{value}", Source($"{type} value=({type}){value};return Tag(Math.Abs(value))*10+Math.Abs(value);")];
        foreach (var type in new[] { "sbyte", "short", "int" })
        foreach (var value in new[] { type + ".MinValue", "-7", "0", "7", type + ".MaxValue" })
            yield return [$"Sign_{type}_{value}", Source($"{type} value=({type})({value});return Tag(Math.Sign(value))*10+Math.Sign(value);")];
        foreach (var type in new[] { "byte", "ushort", "char" })
            yield return [$"unsigned_sign_and_abs_{type}", Source($"{type} value=({type})7;return Tag(Math.Abs(value))*100+Math.Abs(value)*10+Math.Sign(value);")];
        foreach (var type in new[] { "byte", "sbyte", "short", "ushort", "int" })
            yield return [$"bounds_{type}", Source($"{type} lo={type}.MinValue,hi={type}.MaxValue;return Math.Min(lo,hi)==lo&&Math.Max(lo,hi)==hi?7:0;")];
        yield return ["named_evaluation_order", Source("int order=0;int value=Math.Min(val2:Mark(ref order,2),val1:Mark(ref order,1));return order==21?value+6:0;",
            "static int Mark(ref int order,int value){order=order*10+value;return value;}")];
        yield return ["arguments_evaluated_once", Source("int value=3;int result=Math.Max(value++,value++);return result==4&&value==5?7:0;")];
        yield return ["aliases", Source("return M.Min(3,7)+M.Abs(-4);", imports: "using M=System.Math;")];
        yield return ["namespace_alias", Source("return S.Math.Max(3,7);", imports: "using S=System;")];
        yield return ["static_import", Source("return Min(3,7)+Abs(-4);", imports: "using static System.Math;")];
        yield return ["global_qualified", Source("return global::System.Math.Max(3,7);", imports: "")];
        yield return ["method_group", Source("Func<short,short,short> min=Math.Min;Func<int,int> abs=Math.Abs;return min(3,7)+abs(-4);")];
        yield return ["generic_method_group", Source("return Apply(Math.Min);", "static int Apply<T>(Func<T,T,T> choose){return 0;}static int Apply(Func<int,int,int> choose)=>choose(3,7)+4;")];
        yield return ["source_type_shadow", "using System;class Math{public static int Min(int a,int b)=>7;}static class Program{static int Main()=>Math.Min(3,4);}"];
        yield return ["source_system_type_shadow", "namespace System{static class Math{public static int Min(int a,int b)=>7;}}static class Program{static int Main()=>System.Math.Min(3,4);}"];
        yield return ["source_namespace_shadow", "namespace System.Math{static class Values{public static int Read()=>7;}}static class Program{static int Main()=>System.Math.Values.Read();}"];
        yield return ["local_value_shadow", "using System;class Reader{public int Abs(int value)=>value+4;}static class Program{static int Main(){Reader Math=new();return Math.Abs(3);}}"];
        yield return ["nameof", Source("return nameof(Math)==\"Math\"&&nameof(Math.Min)==\"Min\"?7:0;")];
    }

    [Theory] [MemberData(nameof(Shared))]
    public void Integer_math_matches_fixed_csharp_without_allocating(string name, string source)
    {
        _ = name;
        var expected = CSharpDifferentialTests.ExecuteCSharp(source);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        // The explicit Reader instance in the shadowing case is the sole owning input.
        Assert.Equal(name == "local_value_shadow" ? 1 : 0, result.AllocationCount);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Math.Min(10,(short)-4)")]
    [InlineData("Math.Min((short)-4,10)")]
    [InlineData("Math.Max(0,(byte)7)")]
    [InlineData("Math.Max((ushort)7,0)")]
    public void Integer_constant_overload_selection_matches_fixed_csharp(string expression)
    {
        var source = Source("return " + expression + ";");
        var accepts = CSharpAccepts(source);
        var compilation = FrontendTests.Compile(source);
        Assert.True(accepts == compilation.Success, $"C# accepted: {accepts}\n" + string.Join("\n", compilation.Diagnostics));
        if (accepts) Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
    }

    [Theory]
    [InlineData("sbyte")] [InlineData("short")] [InlineData("int")]
    public void Abs_minimum_panics_even_inside_unchecked(string type)
    {
        var source = Source($"{type} value={type}.MinValue;return unchecked(Math.Abs(value));");
        var error = Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<OverflowException>(error is TargetInvocationException invocation ? invocation.InnerException : error);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("return System.Math.Min(true,false);")]
    [InlineData("return System.Math.Min(1);")]
    [InlineData("return System.Math.Min(val:1,val2:2);")]
    [InlineData("return System.Math.Abs(value:-3,extra:1);")]
    [InlineData("return System.Math.Min<int>(1,2);")]
    [InlineData("const int value=System.Math.Abs(-7);return value;")]
    [InlineData("int value;return System.Math.Abs(value);")]
    [InlineData("int value=1;return System.Math.Abs(ref value);")]
    [InlineData("return Math.Abs(-7);")]
    [InlineData("System.Math value;return 0;")]
    public void Invalid_signatures_constant_uses_and_missing_imports_are_rejected(string body)
    {
        var source = Source(body, imports: "");
        Assert.False(CSharpAccepts(source));
        Assert.False(FrontendTests.Compile(source).Success);
    }

    [Theory]
    [InlineData("return System.Math.Clamp(7,0,10);")]
    [InlineData("return System.Math.DivRem(7,3,out int remainder);")]
    public void Other_math_apis_remain_explicitly_unsupported(string body)
    {
        var source = Source(body);
        Assert.True(CSharpAccepts(source));
        Assert.False(FrontendTests.Compile(source).Success);
    }

    [Fact]
    public void Facade_is_loaded_only_when_its_name_is_present_and_respects_source_definitions()
    {
        var without = FrontendTests.Compile("static class Program{static int Main()=>7;}");
        Assert.True(without.Success, string.Join("\n", without.Diagnostics));
        Assert.DoesNotContain(without.Hir!.Functions, function => function.Symbol.Container == "System.Math");
        var math = FrontendTests.Compile(Source("return Math.Abs(-7);"));
        Assert.True(math.Success, string.Join("\n", math.Diagnostics));
        Assert.Equal(16, math.Hir!.Functions.Count(function => function.Symbol.Container == "System.Math"));
        var source = FrontendTests.Compile("namespace System{static class Math{public static int Min(int a,int b)=>7;}}static class Program{static int Main()=>System.Math.Min(3,4);}");
        Assert.True(source.Success, string.Join("\n", source.Diagnostics));
        Assert.Single(source.Hir!.Functions, function => function.Symbol.Container == "System.Math");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_integer_math_runs_or_panics_at_abs_minimum(bool overflow)
    {
        var source = Source(overflow ? "int value=int.MinValue;return unchecked(Math.Abs(value));" :
            "int calls=0;int low=Math.Min(val2:Next(ref calls,7),val1:Next(ref calls,3));" +
            "short value=-4;return calls==2&&low+Math.Abs(value)==7&&Math.Sign(value)==-1?0:1;",
            "static int Next(ref int calls,int value){calls++;return value;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "integer-math.exe"), optimize: true);
        Assert.Equal(overflow ? 70 : 0, (await ProcessRunner.RunAsync(built.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
