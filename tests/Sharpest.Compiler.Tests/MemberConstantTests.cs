using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MemberConstantTests
{
    private static string Source(string declarations, string body, string members = "") =>
        "using System; enum E { A=1, B=2 } class Leaf { public int Value; } " + declarations +
        " static class Program { static void Output(out int value){value=1;} static int Read(in int value)=>value; " + members +
        " static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["forward", "static class Limits{public const int Value=Later+1, Later=6;}", "return Limits.Value;", "", 7, 0];
        yield return ["cross_type", "class A{public const int Value=B.Value+1;} class B{public const int Value=6;}", "return A.Value;", "", 7, 0];
        yield return ["private", "class C{const int Seed=3; public const int Value=Seed+4;}", "return C.Value;", "", 7, 0];
        yield return ["internal", "class C{internal const int Value=7;}", "return C.Value;", "", 7, 0];
        yield return ["scalar_types", "class C{public const byte B=7; public const char Ch='A'; public const bool Flag=Ch=='A';}", "return C.Flag?C.B:0;", "", 7, 0];
        yield return ["default", "class C{public const E Zero=default; public const bool Flag=default(bool); public const byte B=default;}", "return (int)C.Zero+C.B+(C.Flag?1:0);", "", 0, 0];
        yield return ["unchecked", "class C{public const int Wrap=unchecked(int.MaxValue+1); public const byte Low=unchecked((byte)263);}", "return C.Wrap==int.MinValue?C.Low:0;", "", 7, 0];
        yield return ["readonly_struct", "readonly struct C{public const int Value=7;}", "return C.Value;", "", 7, 0];
        yield return ["record", "readonly record struct C(int Extra,int Value=C.Seed){const int Seed=7;}", "C value=new(0); return value.Value;", "", 7, 0];
        yield return ["instance_method", "class C{const int Seed=7; public int Value()=>Seed;}", "C value=new(); return value.Value();", "", 7, 1];
        yield return ["declaration_initializer", "class C{public const int Seed=7; public int Value=Seed;}", "C value=new(); return value.Value;", "", 7, 1];
        yield return ["constructor_default", "class C{const int Seed=7; public int Value; public C(int value=Seed){Value=value;}}", "C value=new(); return value.Value;", "", 7, 1];
        yield return ["parameter_default", "class C{const int Seed=7; public static int Value(int value=Seed)=>value;}", "int Seed=1; return C.Value();", "", 7, 0];
        yield return ["local_constant", "class C{public const int Seed=6;}", "const int Value=C.Seed+1; return Value;", "", 7, 0];
        yield return ["local_shadow", "", "int Value=7; return Value;", "const int Value=3;", 7, 0];
        yield return ["implicit_in", "class C{public const int Value=7;}", "return Read(C.Value);", "", 7, 0];
        yield return ["stack_length_and_pattern", "class C{public const int Count=3; public const byte Last=2;}", "Span<int> values=stackalloc int[C.Count]{3,5,7}; return C.Last switch {C.Last=>values[C.Last], _=>0};", "", 7, 0];
        yield return ["enum_initializer", "enum Code{Value=Limits.Seed} class Limits{public const int Seed=7;}", "return (int)Code.Value;", "", 7, 0];
        yield return ["nested_enum", "class C{const int Seed=7; public enum Code{Value=Seed} public const Code Value=Code.Value;}", "return (int)C.Value;", "", 7, 0];
        yield return ["enum_matching_name", "class C{public const E E=global::E.A|global::E.B; public const int Value=(int)E+(int)E.A;}", "return C.Value+(int)C.E;", "", 7, 0];
        yield return ["matching_class_local", "class C{public const int Value=7;}", "C C=new(); return C.Value;", "", 7, 1];
        yield return ["generic_owner", "static class C<T>{public const int Value=7;}", "return C<int>.Value;", "", 7, 0];
        yield return ["generic_dependencies", "static class C<T>{public const int Value=C<T>.Seed+1; public const int Seed=6;}", "return C<bool>.Value;", "", 7, 0];
        yield return ["declaration_environment", "namespace Data{enum T{A=7} static class C<T>{public const int Value=Limits.Value;} static class Limits{public const int Value=(int)T.A;}}", "return Data.C<int>.Value;", "", 7, 0];
        yield return ["generic_private", "class C<T>{const int Seed=7; public static int Value()=>C<int>.Seed;}", "return C<bool>.Value();", "", 7, 0];
        yield return ["generic_record", "readonly record struct C<T>(T Value){public const int Seed=7;}", "C<int> value=new(C<bool>.Seed); return value.Value;", "", 7, 0];
        yield return ["qualified", "namespace Data{static class Limits{public const int Value=7;}}", "return global::Data.Limits.Value;", "", 7, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Member_values_and_uses_match_csharp(string name, string declarations, string body, string members, int expected, int allocations)
    {
        _ = name;
        var source = Source(declarations, body, members);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("class C{public const int Value=Value;}", "return 0;", "SHP3053")]
    [InlineData("class C{public const E E=E.A;}", "return 0;", "SHP3053")]
    [InlineData("readonly record struct C(int Value=Seed){public const int Seed=7;}", "return 0;", "SHP3032")]
    [InlineData("class C{public const int A=B,B=A;}", "return 0;", "SHP3053")]
    [InlineData("class A{public const int X=B.X;} class B{public const int X=A.X;}", "return 0;", "SHP3053")]
    [InlineData("enum Code{X=C.Value} class C{public const int Value=(int)Code.X;}", "return 0;", "SHP3027")]
    [InlineData("class C{public const int Value=int.MaxValue+1;}", "return 0;", "SHP1004")]
    [InlineData("class C{public const int Value=1/0;}", "return 0;", "SHP1004")]
    [InlineData("class C{public const byte Value=256;}", "return 0;", "SHP1004")]
    [InlineData("class C{public const bool Value=1;}", "return 0;", "SHP1004")]
    [InlineData("class C{public const E Value=1;}", "return 0;", "SHP1004")]
    [InlineData("class C{public const int Value=Runtime(); static int Runtime()=>7;}", "return 0;", "SHP1004")]
    [InlineData("class C{public const int Value=Seed; static int Seed=>7;}", "return 0;", "SHP1004")]
    [InlineData("class C{const int Value=7;}", "return C.Value;", "SHP1006")]
    [InlineData("class C<T>{const int Value=7;}", "return C<int>.Value;", "SHP1006")]
    [InlineData("class C{public const int Value=7;}", "C.Value=1; return 0;", "SHP3004")]
    [InlineData("class C{public const int Value=7;}", "C.Value++; return 0;", "SHP3004")]
    [InlineData("class C{public const int Value=7;}", "Output(out C.Value); return 0;", "SHP3004")]
    [InlineData("class C{public const int Value=7;}", "return Read(in C.Value);", "SHP3004")]
    [InlineData("class C{public const int Value=7;}", "ref readonly int alias=ref C.Value; return alias;", "SHP3008")]
    [InlineData("class C{public const int Value=7; public static ref readonly int Bad()=>ref Value;}", "return 0;", "SHP3009")]
    [InlineData("class C{public const int Value=7;}", "C item=new(); return item.Value;", "SHP3003")]
    [InlineData("class C{public const int Value=1; public int Value;}", "return 0;", "SHP1003")]
    [InlineData("class C{public const int Value=1; public int Value=>7;}", "return 0;", "SHP1003")]
    [InlineData("class C{public const int Value=1; public int Value()=>7;}", "return 0;", "SHP1003")]
    [InlineData("readonly record struct C(int Value){public const int Value=7;}", "return 0;", "SHP1003")]
    [InlineData("class C{public const int C=7;}", "return 0;", "SHP1003")]
    [InlineData("class C{static public const int Value=7;}", "return 0;", "SHP0002")]
    [InlineData("class C{readonly public const int Value=7;}", "return 0;", "SHP0002")]
    [InlineData("class C<T>{public const T Value=default;}", "return 0;", "SHP0002")]
    public void Invalid_member_constants_are_rejected(string declarations, string body, string code)
    {
        var source = Source(declarations, body);
        var reference = CSharpCompilation.Create("InvalidMemberConstant", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("const string Value=\"abc\";")]
    [InlineData("const int? Value=null;")]
    [InlineData("const Leaf Value=null;")]
    public void Non_scalar_members_remain_explicitly_unsupported(string member)
    {
        var compilation = FrontendTests.Compile(Source("class C{"+member+"}", "return 0;"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP0002");
    }

    [Fact]
    public void Member_constants_add_no_fields_storage_or_initializer_functions()
    {
        var compilation = FrontendTests.Compile(Source("struct Empty{public const int Value=7;} class C{public const int Value=7; public byte Data;}", "return Empty.Value+C.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Empty(compilation.Hir!.Types.Single(type => type.Name == "Empty").Fields);
        Assert.Equal(0, TargetLayout.Get(compilation.Hir.Types.Single(type => type.Name == "Empty")).Size);
        Assert.Equal("Data", Assert.Single(compilation.Hir.Types.Single(type => type.Name == "C").Fields).Name);
        Assert.DoesNotContain(compilation.Hir.Functions, function => function.Symbol.Name.StartsWith("<init_", StringComparison.Ordinal));
        Assert.DoesNotContain(compilation.Lir!.Functions.SelectMany(function => function.Slots), slot => slot.Name == "Value");
    }

    [Fact]
    public void Named_underscore_constant_is_not_an_output_discard()
    {
        var compilation = FrontendTests.Compile(Source("", "Output(out _); return _;", "const int _=7;"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3004");
    }

    [Fact]
    public void Excessive_forward_dependencies_have_a_bounded_diagnostic()
    {
        var members = string.Join("", Enumerable.Range(0, 258).Select(index => "public const int V"+index+"="+(index==257?"0":"V"+(index+1))+";"));
        var compilation = FrontendTests.Compile(Source("class C{"+members+"}", "return 0;"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3053");
    }

    [Fact]
    public void Cross_file_forward_constants_use_the_declaration_imports_in_either_input_order()
    {
        const string constants = "using Other; namespace Data { public static class Limits { public const int Value=Seed.Value; } }";
        const string other = "namespace Other { public static class Seed { public const int Value=7; } }";
        const string program = "using Data; static class Program { static int Main()=>Limits.Value; }";
        var files = new[] { new SourceFile("program.sp", program), new SourceFile("limits.sp", constants), new SourceFile("seed.sp", other) };
        foreach (var sources in new[] { files, files.Reverse().ToArray() })
        {
            var compilation = Compilation.Create(sources);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(7, compilation.Interpret());
        }
    }

    [Fact]
    public void Interface_constants_keep_the_existing_unsupported_boundary()
    {
        var compilation = FrontendTests.Compile(Source("interface I{const int Value=7;}", "return 0;"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP0002");
    }

    [Fact]
    public void Invalid_aggregate_constants_stop_before_expanding_more_generic_owners()
    {
        var compilation = FrontendTests.Compile(Source("class C<T>{const C<C<T>> Value=default;}", "return 0;"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP0002");
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "forward" or "enum_matching_name" or "generic_record")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_values_match_reference(string name, string declarations, string body, string members, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(declarations, body, members));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
