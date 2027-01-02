using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CSharpDifferentialTests
{
    [Theory]
    [MemberData(nameof(OwnerCases.All), MemberType = typeof(OwnerCases))]
    [MemberData(nameof(BorrowCases.All), MemberType = typeof(BorrowCases))]
    [MemberData(nameof(TwoPhaseBorrowCases.All), MemberType = typeof(TwoPhaseBorrowCases))]
    [MemberData(nameof(RecursiveOwnerCases.All), MemberType = typeof(RecursiveOwnerCases))]
    [MemberData(nameof(OwnedStructCases.All), MemberType = typeof(OwnedStructCases))]
    [MemberData(nameof(FieldMoveCases.All), MemberType = typeof(FieldMoveCases))]
    [MemberData(nameof(FieldAssignmentCases.All), MemberType = typeof(FieldAssignmentCases))]
    [MemberData(nameof(AssignmentExpressionCases.All), MemberType = typeof(AssignmentExpressionCases))]
    [MemberData(nameof(RefLocalCases.All), MemberType = typeof(RefLocalCases))]
    [MemberData(nameof(BorrowReturnCases.All), MemberType = typeof(BorrowReturnCases))]
    [MemberData(nameof(MultiSourceBorrowCases.All), MemberType = typeof(MultiSourceBorrowCases))]
    [MemberData(nameof(ConditionalRefCases.All), MemberType = typeof(ConditionalRefCases))]
    [MemberData(nameof(BorrowRestorationCases.All), MemberType = typeof(BorrowRestorationCases))]
    [MemberData(nameof(BorrowProjectionCases.All), MemberType = typeof(BorrowProjectionCases))]
    [MemberData(nameof(ArrayCases.All), MemberType = typeof(ArrayCases))]
    [MemberData(nameof(OwnedArrayCases.All), MemberType = typeof(OwnedArrayCases))]
    [MemberData(nameof(SpanCases.All), MemberType = typeof(SpanCases))]
    [MemberData(nameof(ListCases.All), MemberType = typeof(ListCases))]
    public void Shared_owner_program_values_agree_with_csharp(string name, string source, int expected, int allocations)
    {
        _ = name;
        _ = allocations;
        Assert.Equal(expected, ExecuteCSharp(source));
        Assert.Equal(expected, FrontendTests.Compile(source).Interpret());
    }

    [Theory]
    [MemberData(nameof(ProgramCases.Valid), MemberType = typeof(ProgramCases))]
    public void Shared_subset_agrees_with_actual_csharp_execution(string name, string source, int expected)
    {
        _ = name;
        var sharpest = FrontendTests.Compile(source);
        var csharp = ExecuteCSharp(source);
        Assert.Equal(expected, csharp);
        Assert.Equal(csharp, sharpest.Interpret());
    }

    [Fact]
    public void Seeded_arithmetic_and_control_flow_programs_match_csharp()
    {
        var random = new Random(1733);
        for (var i = 0; i < 80; i++)
        {
            var start = random.Next(-100, 100);
            var rounds = random.Next(1, 25);
            var multiplier = random.Next(1, 20);
            var shift = random.Next(-50, 50);
            var source = $$"""
                static class Program
                {
                    static int Main()
                    {
                        int value = {{start}};
                        for (int i = 0; i < {{rounds}}; i++)
                        {
                            value = value * {{multiplier}} + i;
                            if ((value & 3) == 0) value ^= value >> {{shift}};
                            else value += (value < 0 ? -7 : 13);
                        }
                        return value;
                    }
                }
                """;
            var sharpest = FrontendTests.Compile(source);
            Assert.True(sharpest.Success, string.Join("\n", sharpest.Diagnostics));
            Assert.Equal(ExecuteCSharp(source), sharpest.Interpret());
        }
    }

    [Theory]
    [InlineData("/")]
    [InlineData("%")]
    public void Runtime_minimum_divided_by_negative_one_is_an_explicit_failure(string op)
    {
        var source = $"static class Program {{ static int Main() {{ int x=-2147483648; int y=-1; return x {op} y; }} }}";
        var error = Assert.ThrowsAny<Exception>(() => ExecuteCSharp(source));
        Assert.IsType<OverflowException>(error is TargetInvocationException invocation ? invocation.InnerException : error);
        Assert.Throws<SharpestPanicException>(() => FrontendTests.Compile(source).Interpret());
    }

    internal static int ExecuteCSharp(string source, string? referenceSupport = null, LanguageVersion languageVersion = LanguageVersion.CSharp12,
        OptimizationLevel optimizationLevel = OptimizationLevel.Release, bool allowUnsafe = false, IReadOnlyList<string>? additionalSources = null, string[]? programArguments = null, TextWriter? output = null, TextWriter? error = null, TextReader? input = null, bool topLevel = false)
    {
        var options = new CSharpParseOptions(languageVersion);
        var tree = CSharpSyntaxTree.ParseText(source, options);
        var trees = (referenceSupport is null ? new[] { tree } : new[] { tree, CSharpSyntaxTree.ParseText(referenceSupport, options) })
            .Concat((additionalSources ?? []).Select(text => CSharpSyntaxTree.ParseText(text, options)));
        var references = new List<MetadataReference> { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) };
        if (output is not null || error is not null || input is not null)
        {
            references.Add(MetadataReference.CreateFromFile(typeof(Console).Assembly.Location));
            references.Add(MetadataReference.CreateFromFile(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll")));
        }
        var compiler = CSharpCompilation.Create("CSharpReference_" + Guid.NewGuid().ToString("N"), trees,
            references,
            new CSharpCompilationOptions(topLevel ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary, checkOverflow: false,
                optimizationLevel: optimizationLevel, allowUnsafe: allowUnsafe));
        using var buffer = new MemoryStream();
        var emit = compiler.Emit(buffer);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics));
        buffer.Position = 0;
        var context = new AssemblyLoadContext("CSharpReference", isCollectible: true);
        var previousOutput = Console.Out;
        var previousError = Console.Error;
        var previousInput = Console.In;
        if (output is not null) Console.SetOut(output);
        if (error is not null) Console.SetError(error);
        if (input is not null) Console.SetIn(input);
        try
        {
            var assembly = context.LoadFromStream(buffer);
            var entry = topLevel ? assembly.EntryPoint! : assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
                .Single(m => m.Name == "Main" && m.GetParameters().Length == (programArguments is null ? 0 : 1));
            return entry.Invoke(null, topLevel ? [programArguments ?? []] : programArguments is null ? null : [programArguments]) is int result ? result : 0;
        }
        finally
        {
            if (output is not null) Console.SetOut(previousOutput);
            if (error is not null) Console.SetError(previousError);
            if (input is not null) Console.SetIn(previousInput);
            context.Unload();
        }
    }
}
