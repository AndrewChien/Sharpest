using System.Text.RegularExpressions;
using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class BorrowReturnTests
{
    [Theory]
    [InlineData("int n=1; ref int r=ref GetInt(ref n); n=2; return r;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref GetInt(ref n); int x=n; return r+x;", "OWN2002")]
    [InlineData("int n=1; ref readonly int r=ref GetFrozenInt(in n); n=2; return r;", "OWN2002")]
    [InlineData("int n=1; ref readonly int r=ref GetFrozenInt(in n); GetInt(ref n)=2; return r;", "OWN2002")]
    [InlineData("int n=1; ref int r=ref GetFrozenInt(in n); return r;", "SHP3006")]
    [InlineData("int n=1; GetFrozenInt(in n)=2; return n;", "SHP3006")]
    [InlineData("int n=1; GetFrozenInt(in n)++; return n;", "SHP3006")]
    [InlineData("int n=1; SetInt(ref GetFrozenInt(in n),2); return n;", "SHP3006")]
    [InlineData("Node n=MakeNode(1); Node p=GetFrozenNode(in n); return p.Value;", "OWN2003")]
    [InlineData("Node n=MakeNode(1); GetFrozenNode(in n).Value=2; return n.Value;", "SHP3006")]
    [InlineData("Node n=MakeNode(1); ref Node r=ref GetNode(ref n); Node p=n; return r.Value;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); ref Node r=ref BoxChild(ref b); b=MakeBox(2); return r.Value;", "OWN2002")]
    [InlineData("Box b=MakeBox(1); ref Node r=ref BoxChild(ref b); b.Value=MakeOwner(2); return r.Value;", "OWN2002")]
    [InlineData("Node n=MakeNode(1); ref Node r=ref GetNode(ref n); Node p=r; return r.Value;", "OWN2001")]
    [InlineData("int n; ref int r=ref GetInt(ref n); return r;", "SHP2001")]
    [InlineData("return GetFrozenInt(7);", "SHP3010")]
    [InlineData("return GetFrozenValue(MakeNode(7));", "SHP3010")]
    [InlineData("ref readonly Node r=ref GetFrozenNode(MakeNode(7)); return r.Value;", "SHP3010")]
    public void Returned_borrows_protect_their_source(string body, string code) => Reject(BorrowReturnCases.Source(body), code);

    [Theory]
    [InlineData("static ref int Bad() { int n=1; return ref n; }", "SHP3010")]
    [InlineData("static ref int Bad(int n) => ref n;", "SHP3010")]
    [InlineData("static ref int Bad(Node n) => ref n.Value;", "SHP3010")]
    [InlineData("static ref int Bad(ref int input) { Node n=MakeNode(7); return ref n.Value; }", "SHP3010")]
    [InlineData("static ref int Bad(ref int input) { int n=1; ref int r=ref n; return ref r; }", "SHP3010")]
    [InlineData("static ref readonly int Bad(in int input) => ref GetFrozenInt(7);", "SHP3010")]
    [InlineData("static ref int Bad(ref int input) { return input; }", "SHP3009")]
    [InlineData("static ref int Bad(ref int input) { return; }", "SHP3009")]
    [InlineData("static ref bool Bad(ref int input) => ref input;", "SHP1004")]
    [InlineData("static ref int Bad(in int input) => ref input;", "SHP3006")]
    [InlineData("static ref int Bad(in Node input) => ref input.Value;", "SHP3006")]
    [InlineData("static ref int Bad(ref int input) => ref GetFrozenInt(in input);", "SHP3006")]
    [InlineData("static ref int Bad(ref int left,ref int right) => ref left;", "SHP3010")]
    [InlineData("static ref int Bad(ref Coord p,bool choose) { if(choose) return ref p.X; return ref p.Y; }", "SHP3011")]
    [InlineData("static ref int Bad(ref Coord p,bool choose) { ref int x=ref p.X; ref int y=ref p.Y; if(choose) return ref x; return ref y; }", "SHP3011")]
    [InlineData("static ref int Bad(ref int input) => ref Bad(ref input);", "SHP3010")]
    [InlineData("static ref int Bad(ref Coord p,bool choose) { if(choose) return ref p.X; }", "SHP2002")]
    [InlineData("static ref Node Bad(ref Owner o) { Node n=o.Child; return ref o.Child; }", "OWN2001")]
    [InlineData("static ref int Bad(ref Owner o) { Node n=o.Child; return ref o.Tag; }", "OWN2001")]
    [InlineData("static ref Node Bad(ref Owner o) { ref Node r=ref o.Child; Node n=r; return ref r; }", "OWN2001")]
    [InlineData("static ref int Bad(ref int n) => ref 7;", "SHP3009")]
    public void Return_contracts_reject_escaping_or_ambiguous_locations(string declaration, string code) =>
        Reject(BorrowReturnCases.Source("return 0;").Replace("public static int Main()", declaration + "\npublic static int Main()"), code);

    [Fact]
    public void Actual_pointer_results_are_distinct_from_checked_provenance_and_capture_attributes_are_updated()
    {
        var compilation = FrontendTests.Compile(BorrowReturnCases.Source("Node n=MakeNode(7); ref readonly Node r=ref ForwardFrozen(in n); return r.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        var functions = compilation.Lir!.Functions;
        foreach (var function in functions.Where(f => f.Symbol.ReturnMode != ParameterMode.Value))
        {
            var line = Regex.Match(ir, @"^define internal ptr @s" + function.Symbol.Id + @"\([^\r\n]+", RegexOptions.Multiline).Value;
            Assert.NotEmpty(line);
            Assert.DoesNotContain("nocapture", line);
            Assert.NotNull(function.Symbol.BorrowReturn);
        }
        Assert.Contains("ptr nocapture readonly", ir);
        Assert.Contains(functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirCall>(), c => c.ReferenceTarget is not null);
        Assert.Contains(functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirLoad>(), l => l.Source.AddressReference is not null);
        var root = functions.Single(f => f.Symbol.Name == "GetFrozenNode");
        var payload = functions.Single(f => f.Symbol.Name == "GetFrozenValue");
        Assert.False(root.Symbol.PassesObjectPayload(0));
        Assert.True(payload.Symbol.PassesObjectPayload(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_scope_exit_validates_borrowed_storage_without_accessing_or_dropping_it(bool moved)
    {
        var program = new OwnershipProgram([new("a"), new("b")], [new(0,
            moved ? [new Allocate("a", "A"), new Move("a", "b"), new CheckInitialized("a", "exit")]
                : [new Allocate("a", "A"), new Borrow("r", "a", BorrowKind.Exclusive), new CheckInitialized("a", "exit"), new ReadLoan("r")],
            new OwnershipReturn())]);
        var result = OwnershipChecker.Check(program);
        if (moved) Assert.Contains(result.Diagnostics, d => d.Code == "OWN2001" && d.Site == "exit");
        else
        {
            Assert.True(result.Success, string.Join("\n", result.Diagnostics));
            Assert.Equal(1, ResourceTrace.Run(program).DropCount);
        }
    }

    [Theory]
    [InlineData("Node n=MakeNode(1); GetNode(ref n)=MakeNode(7); return n.Value;", new[] { "allocate:Node#1", "allocate:Node#2", "drop:Node#1", "drop:Node#2" })]
    [InlineData("int n=1; ref int r=ref WithTemporary(ref n,MakeNode(8)); r=7; return n;", new[] { "allocate:Node#1", "drop:Node#1" })]
    [InlineData("Node n=MakeNode(7); ref Node r=ref TakeAndRestore(ref n); return r.Value;", new[] { "allocate:Node#1", "allocate:Node#2", "drop:Node#1", "drop:Node#2" })]
    public void Returned_aliases_preserve_resource_identity(string body, string[] events)
    {
        var compilation = FrontendTests.Compile(BorrowReturnCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(events, compilation.InterpretWithResources().Events);
    }

    [Theory]
    [InlineData("ref", "ref")]
    [InlineData("ref readonly", "in")]
    public void Borrowed_results_are_not_exposed_through_the_value_only_C_ABI(string result, string input)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("exports.cs",
            $"static class Api {{ public static {result} int Get({input} int n) => ref n; }}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("get", "Api.Get")]));
    }

    [WindowsTheory]
    [InlineData("Node n=MakeNode(1); GetNode(ref n)=MakeNode(7); return n.Value;")]
    [InlineData("Owner o=MakeOwner(1); ref Node r=ref ForwardChild(ref o); r=MakeNode(7); return o.Child.Value;")]
    [InlineData("Node n=MakeNode(7); ref readonly Node r=ref ForwardFrozen(in n); return r.Value;")]
    public void Borrowed_results_do_not_force_heap_or_stack_storage(string body)
    {
        var compilation = FrontendTests.Compile(BorrowReturnCases.Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "returns.codegen.ll");
        NativeLlvm.EmitObject(compilation.EmitLlvm(), Path.Combine(directory.Path, "returns.obj"), true, compilation.Lir!.Types, path);
        var ir = File.ReadAllText(path);
        Assert.DoesNotContain("@HeapAlloc", ir);
        Assert.DoesNotContain("@HeapFree", ir);
        Assert.DoesNotContain("alloca", ir);
    }

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code && d.Location.Line > 1);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
