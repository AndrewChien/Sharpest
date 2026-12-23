using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class AssignmentExpressionTests
{
    [Theory]
    [InlineData("Box b=MakeBox(1); Leaf r=(b.Child=MakeLeaf(7)); return b.Child.Value;", "OWN2001")]
    [InlineData("Box b=MakeBox(1); Leaf r=(b.Child=MakeLeaf(7)); Box whole=b; return 0;", "OWN2001")]
    [InlineData("Bundle b=MakeBundle(1); Owner r=(b.Left=Make(7)); return b.Left.Tag;", "OWN2001")]
    [InlineData("Box b=MakeBox(1); return PairLeaves(b.Child=MakeLeaf(7),b.Child);", "OWN2001")]
    [InlineData("Box b=MakeBox(1); if(Test()) ConsumeLeaf(b.Child=MakeLeaf(7)); return b.Child.Value;", "OWN2001")]
    [InlineData("Box b=MakeBox(1); for(int i=0;i<3;i++) ConsumeLeaf(b.Child=MakeLeaf(i)); return b.Child.Value;", "OWN2001")]
    [InlineData("Bundle b; Leaf r=(b.Left.Child=MakeLeaf(7)); return b.Left.Tag;", "SHP2001")]
    [InlineData("Box b; Leaf r=(b.Child=MakeLeaf(7)); return r.Value;", "SHP2001")]
    [InlineData("Duo d=MakeDuo(1); Box gone=d.Left; Leaf r=(d.Left.Child=MakeLeaf(7)); return r.Value;", "OWN2001")]
    [InlineData("Box b=MakeBox(1); return Frozen(in b,ConsumeLeaf(b.Child=MakeLeaf(7)));", "OWN2002")]
    [InlineData("Box b=MakeBox(1); return ReadAndValue(b.Child=MakeLeaf(7),SetLeaf(ref b.Child,8));", "OWN2002")]
    [InlineData("Box b=MakeBox(1); return ReadAndValue(b.Child=MakeLeaf(7),ConsumeLeaf(b.Child));", "OWN2002")]
    [InlineData("Box b=MakeBox(1); return Set(ref b.Child.Value,ConsumeLeaf(b.Child=MakeLeaf(7)));", "OWN2002")]
    [InlineData("Box b=MakeBox(1); b.Child=(b=MakeBox(7)).Child; return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); return MutateBox(ref b,ConsumeLeaf(b.Child=MakeLeaf(7)));", "OWN2002")]
    [InlineData("Box b=MakeBox(1); Leaf r=(b.Child=MakeLeaf(7)); return ReadLeaf(in b.Child);", "OWN2001")]
    [InlineData("Owner o=Make(1); Leaf r=(o.Child=MakeLeaf(7)); return Consume(o);", "OWN2001")]
    [InlineData("Holder h=MakeHolder(1); Leaf r=(h.Value.Left=Make(7)).Child; return Consume(h.Value.Left);", "OWN2001")]
    [InlineData("Box b=MakeBox(1); return ReadAndValue(b.Child=MakeLeaf(7),ConsumeBox(b));", "OWN2002")]
    public void Consumed_results_leave_holes_and_borrowed_results_protect_the_destination(string body, string code)
    {
        var source = AssignmentExpressionCases.Source(body).Replace("public static int Main()", """
            static int ConsumeBox(Box box) => box.Tag;
            public static int Main()
            """);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static Leaf Bad(ref Box b) => b.Child=MakeLeaf(7);", "OWN2001")]
    [InlineData("static Leaf Bad(in Box b) => b.Child=MakeLeaf(7);", "SHP3006")]
    [InlineData("static Owner Bad(ref Holder h) => h.Value.Left=Make(7);", "OWN2001")]
    public void Function_contracts_include_result_moves(string declaration, string code)
    {
        var source = AssignmentExpressionCases.Source("return 0;").Replace("public static int Main()", declaration + " public static int Main()");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("Box b=MakeBox(1); Leaf r=(b.Child=MakeLeaf(7)); return r.Value;", 7,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#2", "drop:Leaf#3", "drop:Box#1" })]
    [InlineData("Box b=MakeBox(1); Leaf r=(b.Child=b.Child=MakeLeaf(7)); return r.Value;", 7,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#2", "drop:Leaf#3", "drop:Box#1" })]
    [InlineData("Box b=MakeBox(1); return PairLeaves(b.Child=MakeLeaf(7),b.Child=MakeLeaf(8));", 78,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#2", "allocate:Leaf#4", "drop:Leaf#4", "drop:Leaf#3", "drop:Box#1" })]
    [InlineData("Box b=MakeBox(5); Leaf r=(b.Child=SwapLeaf(ref b.Child,8)); return r.Value;", 5,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#3", "drop:Leaf#2", "drop:Box#1" })]
    [InlineData("Leaf r=AssignedReturn(7); return r.Value;", 7,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#2", "drop:Box#1", "drop:Leaf#3" })]
    [InlineData("Box b=MakeBox(1); int x=(b.Child=MakeLeaf(7)).Value; return x+b.Child.Value;", 14,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#2", "drop:Leaf#3", "drop:Box#1" })]
    public void Result_moves_preserve_the_specified_drop_order(string body, int expected, string[] events)
    {
        var compilation = FrontendTests.Compile(AssignmentExpressionCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(events, result.Events);
    }

    [WindowsTheory]
    [InlineData("Box b=MakeBox(1); Leaf r=(b.Child=MakeLeaf(7)); return r.Value+b.Tag;")]
    [InlineData("Bundle b=MakeBundle(1); Owner r=(b.Left=Make(7)); return r.Child.Value+b.Right.Value;")]
    [InlineData("Holder h=MakeHolder(1); Owner r=(h.Value.Left=Make(7)); return r.Child.Value+h.Value.Right.Value;")]
    [InlineData("Box b=MakeBox(1); return PairLeaves(b.Child=MakeLeaf(7),b.Child=MakeLeaf(8));")]
    public void Assignment_results_do_not_force_heap_or_aggregate_storage(string body)
    {
        var compilation = FrontendTests.Compile(AssignmentExpressionCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var codegenPath = Path.Combine(directory.Path, "result.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLlvm(), Path.Combine(directory.Path, "result.obj"), true, compilation.Lir!.Types, codegenPath);
        var codegen = File.ReadAllText(codegenPath);
        Assert.DoesNotContain("@HeapAlloc", codegen);
        Assert.DoesNotContain("@HeapFree", codegen);
        Assert.DoesNotContain("alloca", codegen);
    }

    [WindowsTheory]
    [InlineData(true)]
    public void Heap_embedded_assignment_result_generates_the_same_object_as_an_explicit_move(bool optimize)
    {
        const string setup = "Holder h=MakeHolder(1); ";
        const string end = "return r.Child.Value+h.Value.Right.Value;";
        var expression = FrontendTests.Compile(AssignmentExpressionCases.Source(setup + "Owner r=(h.Value.Left=Make(7)); " + end));
        var expanded = FrontendTests.Compile(AssignmentExpressionCases.Source(setup + "h.Value.Left=Make(7); Owner r=h.Value.Left; " + end));
        Assert.True(expression.Success, string.Join("\n", expression.Diagnostics));
        Assert.True(expanded.Success, string.Join("\n", expanded.Diagnostics));
        using var directory = new TestDirectory();
        var expressionPath = Path.Combine(directory.Path, "expression.obj");
        var expandedPath = Path.Combine(directory.Path, "expanded.obj");
        NativeLlvm.EmitObject(expression.EmitLlvm(), expressionPath, optimize, expression.Lir!.Types);
        NativeLlvm.EmitObject(expanded.EmitLlvm(), expandedPath, optimize, expanded.Lir!.Types);
        Assert.Equal(File.ReadAllBytes(expandedPath), File.ReadAllBytes(expressionPath));
    }
}
