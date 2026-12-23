using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FieldMoveTests
{
    [Theory]
    [InlineData("Owner o=Make(1); Leaf leaf=o.Child; return o.Child.Value;", "OWN2001")]
    [InlineData("Owner o=Make(1); Leaf leaf=o.Child; return Consume(o);", "OWN2001")]
    [InlineData("Box b=MakeBox(1); Leaf leaf=b.Child; return TakeBox(b).Value;", "OWN2001")]
    [InlineData("Duo d=MakeDuo(1); Leaf leaf=d.Left.Child; Box left=d.Left; return 0;", "OWN2001")]
    [InlineData("Duo d=MakeDuo(1); Leaf leaf=d.Left.Child; Duo moved=d; return 0;", "OWN2001")]
    [InlineData("Holder h=MakeHolder(1); Leaf leaf=h.Value.Left.Child; Owner left=h.Value.Left; return 0;", "OWN2001")]
    [InlineData("Box b=MakeBox(1); Leaf first=b.Child; Leaf second=b.Child; return 0;", "OWN2001")]
    [InlineData("Owner o=Make(1); if(Test()) { Leaf leaf=o.Child; } return Consume(o);", "OWN2001")]
    [InlineData("Box b=MakeBox(1); if(Test()) { Leaf leaf=b.Child; } return ReadBox(in b);", "OWN2001")]
    [InlineData("Owner o=Make(1); for(int i=0;i<3;i++) { Leaf leaf=o.Child; } return 0;", "OWN2001")]
    [InlineData("Owner o=Make(1); while(Test()) { Leaf leaf=o.Child; } return 0;", "OWN2001")]
    [InlineData("Owner o=Make(1); Leaf leaf=o.Child; for(int i=0;i<1;i++) o.Child=MakeLeaf(2); return Consume(o);", "OWN2001")]
    [InlineData("Owner o=Make(1); Owner old=o; o.Child=MakeLeaf(2); return o.Tag;", "OWN2001")]
    [InlineData("Owner o; o.Child=MakeLeaf(1); return Consume(o);", "SHP2001")]
    [InlineData("Owner o; o.Tag=1; return o.Child.Value;", "SHP2001")]
    [InlineData("Owner o; o.Child.Value=1; return 0;", "SHP2001")]
    [InlineData("Owner o; if(Test()) o.Child=MakeLeaf(1); o.Tag=2; return Consume(o);", "SHP2001")]
    [InlineData("Box b; b.Child=MakeLeaf(1); return 0;", "SHP2001")]
    [InlineData("Box b=MakeBox(1); Box moved=b; b.Child=MakeLeaf(2); return 0;", "OWN2001")]
    [InlineData("Duo d=MakeDuo(1); Box moved=d.Left; d.Left.Child=MakeLeaf(2); return 0;", "OWN2001")]
    [InlineData("Owner o=Make(1); return BorrowAndTake(in o,o.Child);", "OWN2002")]
    [InlineData("Owner o=Make(1); return SameField(in o.Child,o.Child);", "OWN2002")]
    [InlineData("Box b=MakeBox(1); return SameBox(ref b,b.Child);", "OWN2002")]
    public void Invalid_paths_are_rejected_across_moves_initialization_and_loans(string body, string code)
    {
        var source = FieldMoveCases.Source(body).Replace("public static int Main()", """
            static int ReadBox(in Box b) => b.Child.Value;
            static int BorrowAndTake(in Owner o,Leaf leaf) => leaf.Value;
            static int SameField(in Leaf a,Leaf b) => b.Value;
            static int SameBox(ref Box a,Leaf b) => b.Value;
            public static int Main()
            """);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static Leaf Invalid(in Owner o) => o.Child;", "OWN2006")]
    [InlineData("static Leaf Invalid(in Box b) => b.Child;", "OWN2006")]
    [InlineData("static Leaf Invalid(in Holder h) => h.Value.Left.Child;", "OWN2006")]
    [InlineData("static Leaf Invalid(ref Owner o) => o.Child;", "OWN2001")]
    [InlineData("static Leaf Invalid(ref Box b) => b.Child;", "OWN2001")]
    [InlineData("static Leaf Invalid(ref Holder h) => h.Value.Left.Child;", "OWN2001")]
    [InlineData("static Box Invalid(Box b) { Leaf child=b.Child; return b; }", "OWN2001")]
    public void Function_contracts_prevent_freeze_violations_and_partial_returns(string declaration, string code)
    {
        var source = FieldMoveCases.Source("return 0;").Replace("public static int Main()", declaration + " public static int Main()");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("Leaf escaped; { Box b=MakeBox(5); escaped=b.Child; } return escaped.Value;", 5,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "drop:Box#1", "drop:Leaf#2" }, 20)]
    [InlineData("Duo d=MakeDuo(5); Leaf child=d.Left.Child; return child.Value;", 5,
        new[] { "allocate:Duo#1", "allocate:Box#2", "allocate:Leaf#3", "allocate:Leaf#4",
            "drop:Leaf#3", "drop:Box#2", "drop:Leaf#4", "drop:Duo#1" }, 48)]
    [InlineData("Bundle b; b.Right=MakeLeaf(3); b.Left.Child=MakeLeaf(5); return 0;", 0,
        new[] { "allocate:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2", "drop:Leaf#1" }, 8)]
    public void Partial_drop_releases_only_remaining_fields_in_declaration_order(string body, int expected, string[] events, long bytes)
    {
        var compilation = FrontendTests.Compile(FieldMoveCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(events, result.Events);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(bytes, result.TotalAllocatedPayloadBytes);
        Assert.Equal(bytes, result.PeakLivePayloadBytes);
    }

    [Fact]
    public void Partial_kernel_matches_independent_output_and_payload_constants()
    {
        var kernel = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs", "OwnedObjectKernels.cs"));
        var compilation = FrontendTests.Compile(kernel +
            "\npublic static class Entry { public static int Main() => Kernels.PartialOwned(4,7); }");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(52385, result.ExitCode);
        Assert.Equal(8, result.AllocationCount);
        Assert.Equal(8, result.DropCount);
        Assert.Equal(2, result.PeakLiveObjects);
        Assert.Equal(32, result.TotalAllocatedPayloadBytes);
        Assert.Equal(8, result.PeakLivePayloadBytes);
    }

    [WindowsTheory]
    [InlineData(true)]
    public void Field_moves_and_partial_initialization_allow_allocation_elimination(bool optimize)
    {
        var compilation = FrontendTests.Compile(FieldMoveCases.Source(
            "Owner o; o.Child=MakeLeaf(5); o.Tag=7; Leaf leaf=o.Child; o.Child=MakeLeaf(9); return leaf.Value+Consume(o);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var codegenPath = Path.Combine(directory.Path, "partial.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLlvm(), Path.Combine(directory.Path, "partial.obj"), optimize, compilation.Lir!.Types, codegenPath);
        var codegen = File.ReadAllText(codegenPath);
        Assert.DoesNotContain("@HeapAlloc", codegen);
        Assert.DoesNotContain("@HeapFree", codegen);
        Assert.DoesNotContain("alloca", codegen);
    }
}
