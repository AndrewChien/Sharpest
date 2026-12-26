using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FrontendTests
{
    [Theory]
    [MemberData(nameof(ProgramCases.Valid), MemberType = typeof(ProgramCases))]
    public void Reference_execution_matches_specified_result(string name, string source, int expected)
    {
        _ = name;
        var compilation = Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(expected, compilation.Interpret());
    }

    [Theory]
    [InlineData("int x; return x;", "SHP2001")]
    [InlineData("int x; if(Test()) x=1; return x;", "SHP2001")]
    [InlineData("int x; while(Test()) { x=1; } return x;", "SHP2001")]
    [InlineData("int x; bool b = Test() && ((x=1)==1); return x;", "SHP2001")]
    [InlineData("int x; bool b = Test() || ((x=1)==1); return x;", "SHP2001")]
    [InlineData("int x; for(;Test(); x++) { } return 0;", "SHP2001")]
    [InlineData("for(int i=0;i<2;i++) { int x; if(i==0) x=1; int y=x; } return 0;", "SHP2001")]
    [InlineData("if(Test()) return 1;", "SHP2002")]
    [InlineData("return missing;", "SHP1002")]
    [InlineData("bool x = 1; return 0;", "SHP1004")]
    [InlineData("if(1) return 0; return 1;", "SHP1004")]
    [InlineData("return Test() + 1;", "SHP1004")]
    [InlineData("return Test(1) ? 0 : 1;", "SHP1004")]
    [InlineData("int Test=0; return Test() ? 0 : 1;", "SHP1002")]
    [InlineData("int x=0; { int x=1; } return x;", "SHP1003")]
    [InlineData("{ int x=1; } int x=0; return x;", "SHP1003")]
    [InlineData("break; return 0;", "SHP1005")]
    [InlineData("continue; return 0;", "SHP1005")]
    [InlineData("return;", "SHP1004")]
    [InlineData("var x = Noop(); return 0;", "SHP1004")]
    [InlineData("return new object();", "SHP0002")]
    [InlineData("throw new Exception();", "SHP0002")]
    [InlineData("checked { return 1; }", "SHP0002")]
    [InlineData("int x = 3L; return x;", "SHP0002")]
    [InlineData("return 1 >>> 1;", "SHP0002")]
    public void Invalid_programs_are_rejected(string body, string code)
    {
        var source = (string)ProgramCases.Case("invalid", body, 0,
            "static bool Test() => true; static void Noop() { }")[1];
        var compilation = Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Source_location_is_preserved()
    {
        var compilation = Compile("static class Program\n{\n    static int Main() => unknown;\n}");
        var diagnostic = Assert.Single(compilation.Diagnostics);
        Assert.Equal("test.sp", diagnostic.Location.Path);
        Assert.Equal(3, diagnostic.Location.Line);
        Assert.Equal(26, diagnostic.Location.Column);
    }

    [Fact]
    public void Void_return_cannot_have_an_expression() => Assert.Contains(
        Compile("static class Program { static void Main() { return Other(); } static void Other() {} }").Diagnostics,
        d => d.Code == "SHP1004");

    [Fact]
    public void Private_method_cannot_be_called_from_another_class() => Assert.Contains(
        Compile("static class Program { static int Main() => Other.Value(); } static class Other { static int Value() => 3; }").Diagnostics,
        d => d.Code == "SHP1006");

    [Fact]
    public void Multiple_files_and_namespace_qualified_calls_work()
    {
        var compilation = Compilation.Create(
            new("main.sp", "namespace App; static class Program { static int Main() => Math.Add(20,22); }"),
            new("math.sp", "namespace App { static class Math { public static int Add(int a,int b) => a+b; } }"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(42, compilation.Interpret());
    }

    [Theory]
    [InlineData("static class Program { static int Mod(int value) => value % 31; static int Main() => Mod(-5); }", "srem i32")]
    [InlineData("static class Program { static int Mod() { int value = -5; return value % 31; } static int Main() => Mod(); }", "srem i32")]
    [InlineData("static class Program { static int Mod() { int value = 5; return value % 31; } static int Main() => Mod(); }", "urem i32")]
    public void Remainder_uses_unsigned_operation_only_for_proven_nonnegative_values(string source, string opcode)
    {
        var compilation = Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains(opcode, compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("")]
    [InlineData("class Program { int Main() => 0; }")]
    [InlineData("static class Program { static int Main(int x) => x; }")]
    [InlineData("static class A { static int Main() => 1; } static class B { static int Main() => 2; }")]
    public void Entry_point_is_unambiguous(string source) =>
        Assert.Contains(Compile(source).Diagnostics, d => d.Code == "SHP1001");

    [Theory]
    [InlineData("static class Program { static int X; static int Main() => 0; }")]
    [InlineData("using static System.Math; static class Program { static int Main() => 0; }")]
    [InlineData("#define X\nstatic class Program { static int Main() => 0; }")]
    [InlineData("static class Program { static int Main() => 0; } interface I { static abstract int Read(); }")]
    public void Unsupported_features_do_not_silently_disappear(string source) =>
        Assert.Contains(Compile(source).Diagnostics, d => d.Code == "SHP0002");

    [Fact]
    public void Unused_generic_method_is_checked_without_emitting_a_concrete_body()
    {
        var compilation = Compile("static class Program { static int Main() => 0; static T F<T>(T x) => x; }");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        Assert.Equal("Main", Assert.Single(compilation.Hir!.Functions).Symbol.Name);
    }

    [Fact]
    public void Unused_generic_type_is_checked_without_emitting_open_layouts()
    {
        var compilation = Compile("static class Program { static int Main() => 0; } class Generic<T> { }");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.TypeArguments.Count != 0);
    }

    [Fact]
    public void Unused_interface_is_checked_without_emitting_a_value_layout()
    {
        var compilation = Compile("static class Program { static int Main() => 0; } interface I<T> { }");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.IsInterface);
    }

    [Fact]
    public void Syntax_errors_are_not_accepted() => Assert.Contains(
        Compile("static class Program { static int Main( { }").Diagnostics, d => d.Code == "SHP0001");

    [Fact]
    public void Reference_execution_has_a_budget()
    {
        var compilation = Compile("static class Program { static int Main() { while(true) { } } }");
        Assert.True(compilation.Success);
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret(stepLimit: 100));
    }

    internal static Compilation Compile(string source) => Compilation.Create(new SourceFile("test.sp", source));
}
