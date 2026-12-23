using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnedStructTests
{
    [Theory]
    [InlineData("Owner o=new(); return 0;", "SHP3007")]
    [InlineData("Bundle b=new() { Right=MakeLeaf(1) }; return 0;", "SHP3007")]
    [InlineData("Holder h=new(); return 0;", "SHP3007")]
    [InlineData("Owner o=default; return 0;", "SHP3005")]
    [InlineData("Bundle b=default(Bundle); return 0;", "SHP3005")]
    [InlineData("Owner o; o.Child=MakeLeaf(1); return o.Tag;", "SHP2001")]
    [InlineData("Owner o; return o.Tag;", "SHP2001")]
    [InlineData("Owner a=Make(1); Owner b=a; return a.Child.Value;", "OWN2001")]
    [InlineData("Owner a=Make(1); return Both(a,a);", "OWN2001")]
    [InlineData("Owner a=Make(1); Consume(a); return Read(in a);", "OWN2001")]
    [InlineData("Owner a=Make(1); if(Test()) Consume(a); return a.Tag;", "OWN2001")]
    [InlineData("Owner a=Make(1); Owner b=(a=Make(2)); return a.Tag;", "OWN2001")]
    [InlineData("Owner o=Make(1); Leaf child=o.Child; return o.Child.Value;", "OWN2001")]
    [InlineData("Bundle b=MakeBundle(1); Owner child=b.Left; return b.Left.Tag;", "OWN2001")]
    [InlineData("Bundle b=MakeBundle(1); Owner child=(b.Left=Make(2)); return b.Left.Tag;", "OWN2001")]
    [InlineData("Owner o=Make(1); Overlap(ref o,in o.Child); return 0;", "OWN2002")]
    [InlineData("Owner o=Make(1); ParentAndChild(in o,ref o.Child); return 0;", "OWN2002")]
    [InlineData("Bundle b=MakeBundle(1); Overlap(ref b.Left,in b.Left.Child); return 0;", "OWN2002")]
    public void Invalid_owned_struct_programs_stop_before_codegen(string body, string code)
    {
        var source = OwnedStructCases.Source(body).Replace("public static int Main()", """
            static void Overlap(ref Owner o,in Leaf leaf) { }
            static void ParentAndChild(in Owner o,ref Leaf leaf) { }
            public static int Main()
            """);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("in Owner o", "o=Make(2);", "SHP3006")]
    [InlineData("in Owner o", "o.Child.Value=2;", "SHP3006")]
    [InlineData("in Owner o", "Change(ref o,2);", "SHP3006")]
    [InlineData("in Owner o", "Consume(o);", "OWN2006")]
    [InlineData("ref Owner o", "Consume(o);", "OWN2001")]
    public void Borrowed_aggregate_contracts_apply_to_the_entire_owned_subtree(string parameter, string body, string code)
    {
        var source = OwnedStructCases.Source("Owner o=Make(1); return 0;")
            .Replace("public static int Main()", $"static void Invalid({parameter}) {{ {body} }} public static int Main()");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("new Bundle() { Right=MakeLeaf(3), Left=Make(5) }; return 0;", 0,
        new[] { "allocate:Leaf#1", "allocate:Leaf#2", "drop:Leaf#2", "drop:Leaf#1" }, 8)]
    [InlineData("Bundle b=MakeBundle(5); b.Left=Make(9); return b.Right.Value;", 6,
        new[] { "allocate:Leaf#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#1", "drop:Leaf#3", "drop:Leaf#2" }, 12)]
    [InlineData("Holder h=MakeHolder(5); return h.Value.Left.Child.Value;", 5,
        new[] { "allocate:Holder#1", "allocate:Leaf#2", "allocate:Leaf#3", "drop:Leaf#2", "drop:Leaf#3", "drop:Holder#1" }, 48)]
    public void Inline_owners_add_no_payload_and_drop_fields_in_declaration_order(string body, int expected, string[] events, long bytes)
    {
        var compilation = FrontendTests.Compile(OwnedStructCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(events, result.Events);
        Assert.Equal(result.AllocationCount, result.DropCount);
        Assert.Equal(bytes, result.TotalAllocatedPayloadBytes);
        Assert.Equal(bytes, result.PeakLivePayloadBytes);
    }

    [Fact]
    public void Inline_kernel_retains_only_leaf_payload_in_the_reference_execution()
    {
        var kernel = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs", "OwnedObjectKernels.sp"));
        var compilation = FrontendTests.Compile(kernel +
            "\npublic static class Entry { public static int Main() => Kernels.InlineOwned(4,7); }");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(53985, result.ExitCode);
        Assert.Equal(12, result.AllocationCount);
        Assert.Equal(12, result.DropCount);
        Assert.Equal(3, result.PeakLiveObjects);
        Assert.Equal(48, result.TotalAllocatedPayloadBytes);
        Assert.Equal(12, result.PeakLivePayloadBytes);
    }

    [WindowsTheory]
    [InlineData(true)]
    public void Inline_owners_do_not_prevent_release_allocation_elimination(bool optimize)
    {
        var compilation = FrontendTests.Compile(OwnedStructCases.Source(
            "Bundle b=MakeBundle(5); b.Left=Make(9); return b.Left.Child.Value+b.Right.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var codegenPath = Path.Combine(directory.Path, "inline.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLlvm(), Path.Combine(directory.Path, "inline.obj"), optimize, compilation.Lir!.Types, codegenPath);
        var codegen = File.ReadAllText(codegenPath);
        Assert.DoesNotContain("@HeapAlloc", codegen);
        Assert.DoesNotContain("@HeapFree", codegen);
        Assert.DoesNotContain("alloca", codegen);
    }
}
