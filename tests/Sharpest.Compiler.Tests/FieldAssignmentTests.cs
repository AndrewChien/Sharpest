using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class FieldAssignmentTests
{
    [Theory]
    [InlineData("Box b=MakeBox(1); b.Tag=ConsumeBox(b); return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); b.Child=TakeBox(b); return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); b.Child.Value=ConsumeLeaf(b.Child); return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); b.Child.Value=SetLeaf(ref b.Child,2); return 0;", "OWN2002")]
    [InlineData("Duo d=MakeDuo(1); d.Left.Child.Value=ConsumeBox(d.Left); return 0;", "OWN2002")]
    [InlineData("Duo d=MakeDuo(1); d.Left.Child.Value=ReplaceBox(ref d.Left,2); return 0;", "OWN2002")]
    [InlineData("Owner o=Make(1); o.Child.Value=ReplaceRoot(ref o,2); return 0;", "OWN2002")]
    [InlineData("Holder h=MakeHolder(1); h.Value.Left.Child.Value=ReplaceBundle(ref h.Value,2); return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); b.Tag=(b=MakeBox(2)).Tag; return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); b.Child.Value=Test() ? SetLeaf(ref b.Child,2) : 0; return 0;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); return Frozen(in b,b.Tag=3);", "OWN2002")]
    [InlineData("Box b=MakeBox(1); return MutateBox(ref b,b.Tag=3);", "OWN2002")]
    [InlineData("Duo d=MakeDuo(1); d.Right=d.Left.Child; return d.Left.Child.Value;", "OWN2001")]
    [InlineData("Owner o=Make(1); o.Tag=Consume(o); return Consume(o);", "OWN2001")]
    [InlineData("Owner o=Make(1); o.Child=TakeOwner(o); return o.Tag;", "OWN2001")]
    [InlineData("Box b; b.Child=MakeLeaf(1); return 0;", "SHP2001")]
    [InlineData("Box b=MakeBox(1); Leaf old=b.Child; b.Child.Value=SetLeaf(ref b.Child,2); return 0;", "OWN2001")]
    public void Assignment_addresses_remain_valid_and_value_borrows_still_freeze_payload(string body, string code)
    {
        var source = FieldAssignmentCases.Source(body).Replace("public static int Main()", """
            static int ConsumeBox(Box b) => b.Tag;
            static int ReplaceBox(ref Box b,int next) { b=MakeBox(next); return next; }
            public static int Main()
            """);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Box b=MakeBox(5); b.Child=b.Child; return b.Child.Value;", 5,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "drop:Leaf#2", "drop:Box#1" })]
    [InlineData("Box b=MakeBox(5); b.Child=SwapLeaf(ref b.Child,8); return b.Child.Value;", 5,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#3", "drop:Leaf#2", "drop:Box#1" })]
    [InlineData("Box b=MakeBox(5); b.Child=MakeLeaf(ConsumeLeaf(b.Child)+1); return b.Child.Value;", 6,
        new[] { "allocate:Box#1", "allocate:Leaf#2", "drop:Leaf#2", "allocate:Leaf#3", "drop:Leaf#3", "drop:Box#1" })]
    [InlineData("Owner o=Make(5); o.Tag=Consume(o); return o.Tag;", 5,
        new[] { "allocate:Leaf#1", "drop:Leaf#1" })]
    public void Rhs_completes_before_overwritten_payload_is_released(string body, int expected, string[] events)
    {
        var compilation = FrontendTests.Compile(FieldAssignmentCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(events, result.Events);
        Assert.Equal(result.AllocationCount, result.DropCount);
    }

    [WindowsTheory]
    [InlineData(true)]
    public void Address_reservations_do_not_prevent_allocation_elimination(bool optimize)
    {
        var compilation = FrontendTests.Compile(FieldAssignmentCases.Source(
            "Bundle b=MakeBundle(5); b.Left.Child=b.Right; return b.Left.Child.Value+b.Left.Tag;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "assignment.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLlvm(), Path.Combine(directory.Path, "assignment.obj"), optimize, compilation.Lir!.Types, path);
        var codegen = File.ReadAllText(path);
        Assert.DoesNotContain("@HeapAlloc", codegen);
        Assert.DoesNotContain("@HeapFree", codegen);
        Assert.DoesNotContain("alloca", codegen);
    }

    [Fact]
    public void Transfer_kernel_matches_independent_output_and_resource_counts()
    {
        var kernel = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs", "OwnedObjectKernels.cs"));
        var compilation = FrontendTests.Compile(kernel +
            "\npublic static class Entry { public static int Main() => Kernels.TransferOwned(4,7); }");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(27707, result.ExitCode);
        Assert.Equal(8, result.AllocationCount);
        Assert.Equal(8, result.DropCount);
        Assert.Equal(2, result.PeakLiveObjects);
        Assert.Equal(32, result.TotalAllocatedPayloadBytes);
        Assert.Equal(8, result.PeakLivePayloadBytes);
    }
}
