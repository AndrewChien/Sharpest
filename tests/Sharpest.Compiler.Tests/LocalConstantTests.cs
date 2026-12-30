using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LocalConstantTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        enum E { A=1, B=2 }
        enum Small:byte { Two=2 }
        class Leaf { public int Value; }
        static class Program {
            static int Read(in int value)=>value;
            static void Write(ref int value){value=1;}
            static void Output(out int value){value=1;}
            static int Runtime()=>7;
            static T Echo<T>(T value){const int Count=3; if(Count==3)return value; return value;}
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["chain", "const int One=1, Two=One+1, Seven=(Two<<2)-One; return Seven;", 7, 0];
        yield return ["scalar_types", "const byte B=255; const char C='A'; const bool Flag=B>200&&C=='A'; return Flag?B+C:0;", 320, 0];
        yield return ["default_values", "const int I=default(int), J=default; const char C=default(char); const bool F=default(bool); const byte B=default; return I+J+B+C+(F?1:0);", 0, 0];
        yield return ["enum_values", "const E Both=E.A|E.B; const Small Tiny=Small.Two; return (int)Both+(int)Tiny;", 5, 0];
        yield return ["enum_matching_name", "const E E=E.A; const E Other=E.B; return (int)E+(int)Other+(int)E.A;", 4, 0];
        yield return ["enum_zero", "const E Zero=0, Other=default(E); const byte B=0; const E Third=B; return (int)Zero+(int)Other+(int)Third;", 0, 0];
        yield return ["unchecked_expression", "const int Wrap=unchecked(int.MaxValue+1); const byte Low=unchecked((byte)257); return Wrap==int.MinValue?Low:0;", 1, 0];
        yield return ["unchecked_block", "unchecked {const int Wrap=int.MaxValue+1; const byte Low=(byte)257; return Wrap==int.MinValue?Low:0;}", 1, 0];
        yield return ["checked_expression", "const int Value=checked(3*7); return Value;", 21, 0];
        yield return ["switch_label", "const byte Last=3; int input=3; switch(input){case Last:return 7; default:return 0;}", 7, 0];
        yield return ["relational_pattern", "const int Limit=3; int input=5; return input switch {<=Limit=>1, _=>7};", 7, 0];
        yield return ["array_length", "const int Count=3; int[] values=new int[Count]{1,2,3}; return values[Count-1];", 3, 1];
        yield return ["stack_length", "const int Count=3; Span<int> values=stackalloc int[Count]{3,5,7}; return values[Count-1];", 7, 0];
        yield return ["sibling_scopes", "int total=0; {const int Value=3; total+=Value;} {const int Value=4; total+=Value;} return total;", 7, 0];
        yield return ["implicit_in", "const int Value=7; return Read(Value);", 7, 0];
        yield return ["generic", "return Echo(7);", 7, 0];
        yield return ["owned_initializer", "const int Number=7; Leaf value=new(){Value=Number}; return value.Value;", 7, 1];
        yield return ["zero_enum_arithmetic", "const int Zero=0; const E Value=E.A|Zero; return (int)Value;", 1, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Constant_values_and_uses_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("int runtime=7; const int Value=runtime; return Value;", "SHP1004")]
    [InlineData("const int Value=Runtime(); return Value;", "SHP1004")]
    [InlineData("int runtime=0; const int Value=(runtime=7); return Value;", "SHP1004")]
    [InlineData("const int Value=int.MaxValue+1; return Value;", "SHP1004")]
    [InlineData("unchecked {const int Value=checked(int.MaxValue+1); return Value;}", "SHP1004")]
    [InlineData("const byte Value=(byte)256; return Value;", "SHP1004")]
    [InlineData("const int Value=1/0; return Value;", "SHP1004")]
    [InlineData("const byte Value=256; return Value;", "SHP1004")]
    [InlineData("const char Value=65; return Value;", "SHP1004")]
    [InlineData("const bool Value=1; return Value?1:0;", "SHP1004")]
    [InlineData("const E Value=1; return (int)Value;", "SHP1004")]
    [InlineData("const E Value=Small.Two; return (int)Value;", "SHP1004")]
    [InlineData("const E Value='\\0'; return (int)Value;", "SHP1004")]
    [InlineData("const int Value=7; Value=8; return Value;", "SHP3004")]
    [InlineData("const int Value=7; Value++; return Value;", "SHP3004")]
    [InlineData("const int Value=7; Value+=1; return Value;", "SHP3004")]
    [InlineData("const int Value=7; ref int alias=ref Value; return alias;", "SHP3008")]
    [InlineData("const int Value=7; ref readonly int alias=ref Value; return alias;", "SHP3008")]
    [InlineData("const int Value=7; Write(ref Value); return Value;", "SHP3004")]
    [InlineData("const int Value=7; Output(out Value); return Value;", "SHP3004")]
    [InlineData("const int Value=7; return Read(in Value);", "SHP3004")]
    [InlineData("const int Value=7; {int Value=8;} return Value;", "SHP1003")]
    [InlineData("{int Value=8;} const int Value=7; return Value;", "SHP1003")]
    [InlineData("const int Value=7; const int Value=8; return Value;", "SHP1003")]
    [InlineData("const int First=Later; const int Later=7; return First;", "SHP1004")]
    [InlineData("const int Value=Value; return Value;", "SHP1004")]
    [InlineData("const int E=(int)E.A; return E;", "SHP1004")]
    [InlineData("{const int Local=7;} return Local;", "SHP1002")]
    [InlineData("Output(out _); const int _=7; return _;", "SHP1002")]
    [InlineData("const int _=7; Output(out _); return _;", "SHP3004")]
    public void Invalid_constants_and_writable_uses_are_rejected(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidConstant", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("const string Text=\"abc\"; return 0;")]
    [InlineData("const int? Value=null; return 0;")]
    [InlineData("const Leaf Value=null; return 0;")]
    public void Non_scalar_constants_are_explicitly_outside_this_subset(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP0002");
    }

    [Fact]
    public void Unused_templates_and_borrowed_returns_are_checked()
    {
        var template = FrontendTests.Compile(Source("return 0;", "static int Bad<T>(int value){const int Copy=value; return Copy;}"));
        Assert.Contains(template.Diagnostics, d => d.Code == "SHP1004");
        var returned = FrontendTests.Compile(Source("return 0;", "static ref readonly int Bad(){const int Value=7; return ref Value;}"));
        Assert.Contains(returned.Diagnostics, d => d.Code == "SHP3009");
    }

    [Fact]
    public void Declarations_add_no_runtime_storage_and_returns_use_immediate_values()
    {
        var compilation = FrontendTests.Compile(Source("const int One=1, Seven=(One<<3)-One; return Seven;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var main = compilation.Hir!.Functions.Single(f => f.Symbol.Name == "Main");
        Assert.IsType<HirEmpty>(main.Body.Statements[0]);
        var returned = Assert.IsType<HirReturn>(main.Body.Statements[1]);
        Assert.Equal(7, Assert.IsType<HirConstant>(returned.Value).Value);
        Assert.DoesNotContain(compilation.Lir!.Functions.Single(f => f.Symbol.Name == "Main").Slots,
            slot => slot.Name is "One" or "Seven");
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "enum_matching_name" or "stack_length" or "owned_initializer")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_values_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
