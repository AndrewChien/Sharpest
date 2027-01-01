using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StaticViewEvaluationTests
{
    private static string Source(string body, string members = "", string types = "") =>
        "using System;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    private static string Queries(string type) =>
        $"{type}.IsNaN({type}.NaN),{type}.IsNaN(1),{type}.IsFinite(0),{type}.IsFinite({type}.NaN),{type}.IsInfinity({type}.PositiveInfinity),{type}.IsInfinity(1)";

    [Theory]
    [InlineData("float")]
    [InlineData("double")]
    public void Classification_bytes_match_independent_interpretation(string type)
    {
        var source = Source("ReadOnlySpan<bool> data=[" + Queries(type) + "];return data[0]&&!data[1]&&data[2]&&!data[3]&&data[4]&&!data[5]?7:1;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        var instructions = compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        var data = Assert.Single(instructions.OfType<LirStaticView>());
        Assert.Equal(new byte[] { 1, 0, 1, 0, 1, 0 }, data.Data);
        Assert.DoesNotContain(instructions, i => i is LirStackAlloc);
    }

    [Theory]
    [InlineData("double.IsNaN(-double.NaN)", true)]
    [InlineData("float.IsNaN(-0.0f)", false)]
    [InlineData("double.IsFinite(double.Epsilon)", true)]
    [InlineData("float.IsFinite(float.NegativeInfinity)", false)]
    [InlineData("double.IsInfinity(-double.PositiveInfinity)", true)]
    [InlineData("float.IsInfinity(float.MaxValue)", false)]
    [InlineData("!double.IsNaN(double.NaN)", false)]
    [InlineData("!float.IsInfinity(1)", true)]
    [InlineData("float.IsNaN(float.Epsilon)", false)]
    [InlineData("double.IsInfinity(double.Epsilon)", false)]
    [InlineData("float.IsInfinity((float)double.MaxValue)", true)]
    [InlineData("double.IsFinite((double)float.Epsilon)", true)]
    [InlineData("double.IsNaN((double)float.NaN)", true)]
    public void Nested_scalar_operations_store_canonical_boolean_bytes(string expression, bool expected)
    {
        var source = Source($"ReadOnlySpan<bool> data=[{expression}];return data[0]=={(expected ? "true" : "false")}?7:1;");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var data = Assert.Single(compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirStaticView>());
        Assert.Equal(new byte[] { expected ? (byte)1 : (byte)0 }, data.Data);
    }

    private static string AggregateSource() => Source("var data=Data();return data[0].NaN&&!data[0].Finite&&data[0].Infinite&&data[0].Value==7?7:1;",
        "static ReadOnlySpan<Flags> Data()=>[new(){NaN=double.IsNaN(double.NaN),Finite=float.IsFinite(float.NaN),Infinite=double.IsInfinity(double.PositiveInfinity),Value=7}];",
        "struct Flags{public bool NaN;public bool Finite;public bool Infinite;public int Value;}");

    [Fact]
    public void Aggregate_classifications_keep_static_storage_and_return_provenance()
    {
        var compilation = FrontendTests.Compile(AggregateSource());
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var function = Assert.Single(compilation.Hir!.Functions, f => f.Symbol.Name == "Data");
        Assert.True(Assert.Single(function.Symbol.BorrowReturnSources).IsStatic);
        var data = Assert.Single(compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirStaticView>());
        Assert.Equal(new byte[] { 1, 0, 1, 0, 7, 0, 0, 0 }, data.Data);
    }

    [Theory]
    [InlineData("ReadOnlySpan<double> data=[double.Round(2.5)];return data[0]==2?7:1;")]
    [InlineData("ReadOnlySpan<bool> data=[double.IsNegative(-0.0)];return data[0]?7:1;")]
    [InlineData("double x=double.NaN;ReadOnlySpan<bool> data=[double.IsNaN(x)];return data[0]?7:1;")]
    [InlineData("int calls=0;ReadOnlySpan<bool> data=[double.IsNaN(Next(ref calls))];return calls==1&&data[0]?7:1;")]
    public void Other_runtime_operations_preserve_evaluation_and_storage(string body)
    {
        var compilation = FrontendTests.Compile(Source(body, "static double Next(ref int calls){calls++;return double.NaN;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var instructions = compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        Assert.DoesNotContain(instructions, i => i is LirStaticView);
        Assert.Contains(instructions, i => i is LirStackAlloc);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_static_classifications_and_aggregate_fields_match_interpretation(bool optimize)
    {
        var source = AggregateSource().Replace("var data=Data();", "ReadOnlySpan<bool> a=[" + Queries("float") + "];ReadOnlySpan<bool> b=[" + Queries("double") + "];for(int i=0;i<6;i++)if(a[i]!=(i%2==0)||b[i]!=(i%2==0))return 2;var data=Data();");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "static-queries.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
