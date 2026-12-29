using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StructTests
{
    [Theory]
    [InlineData("Pair p; return p.X;", "SHP2001")]
    [InlineData("Pair p; p.X=1; return Sum(p);", "SHP2001")]
    [InlineData("Pair p; p.X=1; return p.Y;", "SHP2001")]
    [InlineData("Pair p; p.X++; return 0;", "SHP2001")]
    [InlineData("Pair p; p.X+=1; return 0;", "SHP2001")]
    [InlineData("Pair p; if(Test()) p.X=1; p.Y=2; return Sum(p);", "SHP2001")]
    [InlineData("Pair p; while(Test()) { p.X=1; p.Y=2; } return Sum(p);", "SHP2001")]
    [InlineData("Pair p; if(Test()) p.X=1; else p.Y=2; return p.X;", "SHP2001")]
    [InlineData("for(int i=0;i<2;i++) { Pair p; if(i==0) p.X=1; int x=p.X; } return 0;", "SHP2001")]
    [InlineData("State s; s.Point.X=1; s.Point.Y=2; return s.Active ? 1 : 0;", "SHP2001")]
    [InlineData("State s; s.Active=true; s.Done=true; s.Point.X=1; State t=s; return 0;", "SHP2001")]
    [InlineData("Pair p=new() { Missing=1 }; return 0;", "SHP3003")]
    [InlineData("Pair p=new() { X=1, X=2 }; return 0;", "SHP1003")]
    [InlineData("Pair p=new(); return p.Missing;", "SHP3003")]
    [InlineData("Pair p=new() { X=true }; return 0;", "SHP1004")]
    [InlineData("Pair p=new(); Other q=p; return 0;", "SHP1004")]
    [InlineData("Pair p=new(); return p==p ? 1 : 0;", "SHP1004")]
    [InlineData("Pair p=new(); p+=p; return 0;", "SHP1004")]
    [InlineData("Make().X=1; return 0;", "SHP3004")]
    [InlineData("Make().X++; return 0;", "SHP3004")]
    [InlineData("new Pair().X=1; return 0;", "SHP3004")]
    [InlineData("Pair p=new Pair(1); return 0;", "SHP0002")]
    [InlineData("var p=new(); return 0;", "SHP0002")]
    [InlineData("var p=default; return 0;", "SHP0002")]
    public void Invalid_struct_programs_are_rejected_before_codegen(string body, string code)
    {
        var source = """
            struct Pair { public int X; public int Y; }
            struct Other { public int X; public int Y; }
            struct State { public bool Active; public Pair Point; public bool Done; }
            """ + (string)ProgramCases.Case("invalid", body, 0,
                "static Pair Make() => new(); static int Sum(Pair p) => p.X+p.Y; static bool Test() => true;")[1];
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct S { public S Value; }", "SHP3002")]
    [InlineData("struct S { public T Value; } struct T { public S Value; }", "SHP3002")]
    [InlineData("struct S { public static int Value; }", "SHP0002")]
    [InlineData("struct S { public int Value=1; }", "SHP3052")]
    [InlineData("struct S { public int Value; public int Value; }", "SHP1003")]
    [InlineData("struct S { public int Value { get; set; init; } }", "SHP0002")]
    [InlineData("struct S { public S(int x) : this() {} }", "SHP0002")]
    public void Invalid_declarations_are_rejected(string declarations, string code) =>
        Assert.Contains(FrontendTests.Compile(declarations + "static class Program { static int Main() => 0; }").Diagnostics,
            d => d.Code == code);

    [Theory]
    [InlineData("Pair p=new() { X=1 }; return 0;")]
    [InlineData("Pair p=new(); return p.X;")]
    public void Private_fields_are_checked_for_reads_and_initializers(string body) =>
        Assert.Contains(FrontendTests.Compile("struct Pair { private int X; }" +
            (string)ProgramCases.Case("private", body, 0)[1]).Diagnostics, d => d.Code == "SHP1006");

    [Fact]
    public void Type_resolution_works_across_files_with_scoped_using()
    {
        var compilation = Compilation.Create(
            new("main.sp", "namespace App { using Model; static class Program { static int Main() { Value v=new() { Number=23 }; return v.Number; } } }"),
            new("model.sp", "namespace Model; public struct Value { public int Number; }"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(23, compilation.Interpret());
    }

    [Fact]
    public void Ambiguous_imports_do_not_choose_a_type_silently() =>
        Assert.Contains(FrontendTests.Compile("""
            using One; using Two;
            namespace One { struct Value {} }
            namespace Two { struct Value {} }
            static class Program { static int Main() { Value v=new(); return 0; } }
            """).Diagnostics, d => d.Code == "SHP1007");

    [Fact]
    public void Using_scope_does_not_leak_between_files()
    {
        var compilation = Compilation.Create(
            new("main.sp", "static class Program { static int Main() { Value v=new(); return 0; } }"),
            new("model.sp", "using Model; namespace Model { struct Value {} }"));
        Assert.False(compilation.Success);
    }

    [Fact]
    public void Layout_and_capabilities_distinguish_inline_values_and_owning_pointers()
    {
        var compilation = FrontendTests.Compile("""
            struct Empty {}
            struct Pair { public int X; public int Y; }
            struct State { public bool Active; public Pair Point; public bool Done; }
            class Node { public int Number; public Node Next; }
            struct Owner { public bool Active; public Node Value; }
            static class Program { static int Main() => 0; }
            """);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var types = compilation.Hir!.Types.ToDictionary(t => t.Name);
        AssertLayout(types["Empty"], 0, 1);
        AssertLayout(types["Pair"], 8, 4, 0, 4);
        AssertLayout(types["State"], 16, 4, 0, 4, 12);
        AssertLayout(types["Node"], 8, 8);
        var payload = TargetLayout.GetObjectPayload(types["Node"]);
        Assert.Equal(16, payload.Size);
        Assert.Equal(new[] { 0, 8 }, payload.Fields.Select(f => f.Offset));
        AssertLayout(types["Owner"], 16, 8, 0, 8);
        Assert.True(types["State"].IsCopy);
        Assert.True(types["State"].HasDefaultValue);
        Assert.False(types["Node"].IsCopy);
        Assert.False(types["Node"].HasDefaultValue);
        Assert.False(types["Owner"].IsCopy);
        Assert.False(types["Owner"].HasDefaultValue);
    }

    [Fact]
    public void Constructing_an_owned_struct_requires_its_owned_fields()
    {
        var compilation = FrontendTests.Compile("class Node { public int Value; } class Graph { public Node Child; } struct Owner { public Node Node; }" +
            (string)ProgramCases.Case("owner", "var o=new Owner(); return 0;", 0)[1]);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3007");
    }

    [Fact]
    public void Consuming_an_owned_field_assignment_result_moves_the_target()
    {
        var compilation = FrontendTests.Compile("class Leaf {} class Node { public Leaf Child; } static class Program { static int Main() { Node n=new() { Child=new() }; Leaf x=(n.Child=new()); Leaf again=n.Child; return 0; } }");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "OWN2001");
    }

    [Theory]
    [InlineData("Leaf copy=n.Child; return n.Child.Value;", "OWN2001")]
    public void Owned_fields_cannot_be_used_after_moving(string body, string code)
    {
        var compilation = FrontendTests.Compile("class Leaf { public int Value; } class Node { public Leaf Child; } static class Program { static int Main() { Node n=new() { Child=new() }; " + body + " return 0; } }");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    private static void AssertLayout(TypeSymbol type, int size, int alignment, params int[] offsets)
    {
        var layout = TargetLayout.Get(type);
        Assert.Equal(size, layout.Size);
        Assert.Equal(alignment, layout.Alignment);
        Assert.Equal(offsets, layout.Fields.Select(f => f.Offset));
    }
}
