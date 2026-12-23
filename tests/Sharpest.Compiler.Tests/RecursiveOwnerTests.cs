using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RecursiveOwnerTests
{
    [Theory]
    [InlineData("class Leaf {} class Node { public Leaf Child; }", "Node n=new();")]
    [InlineData("class Leaf {} class Node { public Leaf First; public Leaf Second; }", "Node n=new() { First=new() };")]
    [InlineData("class Node { public Node Next; }", "Node n=new();")]
    [InlineData("class A { public B Child; } class B { public A Child; }", "A n=new() { Child=new() };")]
    public void Construction_requires_all_nondefault_fields(string types, string body)
    {
        var compilation = FrontendTests.Compile(types + " static class Program { static int Main() { " + body + " return 0; } }");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3007" && d.Location.Line > 0);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf child=MakeLeaf(1); Node n=new() { Child=child }; return child.Value;", "OWN2001")]
    [InlineData("Node n=Make(1); n.Child=CopyAndConsume(n); return 0;", "OWN2002")]
    [InlineData("Node n=Make(1); n.Child=Copy(in (n=Make(2)).Child); return 0;", "OWN2002")]
    [InlineData("Node n=Make(1); Conflicting(ref n.Child,in n.Child); return 0;", "OWN2002")]
    [InlineData("Node n=Make(1); ParentAndChild(in n,ref n.Child); return 0;", "OWN2002")]
    [InlineData("Node n=Make(1); ChildAndPayload(ref n.Child,ref n.Child.Value); return 0;", "OWN2002")]
    [InlineData("Node n=Make(1); ReadAndConsume(in n.Child,n); return 0;", "OWN2002")]
    public void Moving_or_borrowing_cannot_invalidate_an_owned_subtree(string body, string code)
    {
        var source = RecursiveOwnerCases.Source(body).Replace("public static int Main()", """
            static Leaf CopyAndConsume(Node n) => MakeLeaf(n.Child.Value);
            static void Conflicting(ref Leaf a,in Leaf b) { }
            static void ParentAndChild(in Node a,ref Leaf b) { }
            static void ChildAndPayload(ref Leaf a,ref int b) { }
            static void ReadAndConsume(in Leaf a,Node b) { }
            public static int Main()
            """);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("n.Child=MakeLeaf(1);")]
    [InlineData("Change(ref n.Child,1);")]
    [InlineData("n.Child.Value=1;")]
    public void In_parent_freezes_its_owned_subtree(string mutation)
    {
        var source = RecursiveOwnerCases.Source("Node n=Make(1); Mutate(in n); return 0;")
            .Replace("public static int Main()", "static void Mutate(in Node n) { " + mutation + " } public static int Main()");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3006");
    }

    [Theory]
    [InlineData("Node n=Make(5); return n.Child.Value;", 5,
        new[] { "allocate:Node#1", "allocate:Leaf#2", "drop:Leaf#2", "drop:Node#1" }, 20)]
    [InlineData("new Branch() { Right=MakeLeaf(3), Left=Make(5) }; return 0;", 0,
        new[] { "allocate:Branch#1", "allocate:Leaf#2", "allocate:Node#3", "allocate:Leaf#4",
            "drop:Leaf#4", "drop:Node#3", "drop:Leaf#2", "drop:Branch#1" }, 48)]
    [InlineData("Node n=Make(5); n.Child=MakeLeaf(7); return n.Child.Value;", 7,
        new[] { "allocate:Node#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#2", "drop:Leaf#3", "drop:Node#1" }, 24)]
    public void Reference_drop_is_postorder_and_replacement_waits_for_rhs(string body, int expected, string[] events, long bytes)
    {
        var compilation = FrontendTests.Compile(RecursiveOwnerCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(events, result.Events);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(bytes, result.TotalAllocatedPayloadBytes);
        Assert.Equal(bytes, result.PeakLivePayloadBytes);
    }

    [Fact]
    public void Nested_kernel_logical_payload_and_output_match_independent_constants()
    {
        var kernel = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs", "OwnedObjectKernels.cs"));
        var compilation = FrontendTests.Compile(kernel +
            "\npublic static class Entry { public static int Main() => Kernels.Nested(4,7); }");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(53985, result.ExitCode);
        Assert.Equal(16, result.AllocationCount);
        Assert.Equal(16, result.DropCount);
        Assert.Equal(4, result.PeakLiveObjects);
        Assert.Equal(144, result.TotalAllocatedPayloadBytes);
        Assert.Equal(36, result.PeakLivePayloadBytes);
    }
}
