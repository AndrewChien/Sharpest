using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SourceOwnershipTests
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
    [MemberData(nameof(ConditionalViewCases.All), MemberType = typeof(ConditionalViewCases))]
    [MemberData(nameof(BorrowRestorationCases.All), MemberType = typeof(BorrowRestorationCases))]
    [MemberData(nameof(BorrowProjectionCases.All), MemberType = typeof(BorrowProjectionCases))]
    [MemberData(nameof(ArrayCases.All), MemberType = typeof(ArrayCases))]
    [MemberData(nameof(OwnedArrayCases.All), MemberType = typeof(OwnedArrayCases))]
    [MemberData(nameof(SpanCases.All), MemberType = typeof(SpanCases))]
    [MemberData(nameof(ListCases.All), MemberType = typeof(ListCases))]
    [MemberData(nameof(IntoArrayCases.All), MemberType = typeof(IntoArrayCases))]
    [MemberData(nameof(IterationCases.All), MemberType = typeof(IterationCases))]
    [MemberData(nameof(BorrowedIterationCases.All), MemberType = typeof(BorrowedIterationCases))]
    public void Hir_execution_preserves_values_and_releases_each_resource(string name, string source, int expected, int allocations)
    {
        _ = name;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.InRange(result.PeakLiveObjects, allocations == 0 ? 0 : 1, allocations);
        Assert.DoesNotContain(compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions),
            i => i is LirCopy c && !c.Target.Type.IsCopy);
    }

    [Theory]
    [InlineData("Node a=Make(1); Node b=a; return a.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); return Both(a,a);", "OWN2001")]
    [InlineData("Node a=Make(1); Take(a); return a.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); if(Test()) Take(a); return a.Value;", "OWN2001")]
    [InlineData("Node a=Make(1); while(Test()) Take(a); return 0;", "OWN2001")]
    [InlineData("Node a=Make(1); Node b=(a=Make(2)); return a.Value;", "OWN2001")]
    [InlineData("Node a; return a.Value;", "SHP2001")]
    [InlineData("Node a; a.Value=1; return 0;", "SHP2001")]
    [InlineData("Node a=Make(1); a.Value=Take(a); return 0;", "OWN2002")]
    [InlineData("Node a=Make(1); a.Value=(a=Make(2)).Value; return 0;", "OWN2002")]
    [InlineData("Node a=Make(1); a.Point.X=Take(a); return 0;", "OWN2002")]
    [InlineData("Node a=Make(1); a.Value=Test() ? Take(a) : 3; return 0;", "OWN2002")]
    [InlineData("Node a=default; return 0;", "SHP3005")]
    [InlineData("Make(1).Value=2; return 0;", "SHP3004")]
    public void Invalid_ownership_is_rejected_with_a_source_location(string body, string code)
    {
        var compilation = FrontendTests.Compile(OwnerCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code && d.Location.Line > 1 && d.Location.Column > 0);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Field_rhs_can_read_the_reserved_owner()
    {
        var compilation = FrontendTests.Compile(OwnerCases.Source("Node n=Make(5); n.Value=n.Value+n.Point.X+2; return n.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.InterpretWithResources().ExitCode);
    }

    [Fact]
    public void Scope_cleanup_is_reverse_declaration_order_and_overwrite_is_immediate()
    {
        var compilation = FrontendTests.Compile(OwnerCases.Source("Node a=Make(1); Node b=Make(2); a=Make(3); return 0;"));
        Assert.Equal(["allocate:Node#1", "allocate:Node#2", "allocate:Node#3",
            "drop:Node#1", "drop:Node#2", "drop:Node#3"], compilation.InterpretWithResources().Events);
    }

    [Fact]
    public void Unused_class_metadata_does_not_pull_in_a_heap_runtime()
    {
        var compilation = FrontendTests.Compile("class Node { public int Value; } static class Program { static int Main() => 0; }");
        Assert.True(compilation.Success);
        Assert.DoesNotContain("@HeapAlloc", compilation.EmitLlvm());
        Assert.DoesNotContain("@sharpest_drop", compilation.EmitLlvm());
    }
}
