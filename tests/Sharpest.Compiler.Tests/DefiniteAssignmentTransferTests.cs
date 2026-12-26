using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DefiniteAssignmentTransferTests
{
    [Theory]
    [InlineData("Nested n; n.Pair.X=3; n.Pair.Y=4; n.Tag=5; return n.Pair.X+n.Pair.Y+n.Tag;", true)]
    [InlineData("Nested n; n.Pair.X=3; n.Tag=5; return n.Pair.Y;", false)]
    [InlineData("Nested n; if(Test()) {n.Pair.X=3; n.Pair.Y=4;} else {n.Pair.X=5; n.Pair.Y=6;} n.Tag=7; return Read(n);", true)]
    [InlineData("Nested n; if(Test()) n.Pair.X=3; else n.Pair.Y=4; n.Tag=5; return Read(n);", false)]
    [InlineData("Nested n; Fill(out n.Pair); n.Tag=5; return Read(n);", true)]
    [InlineData("Nested n; Fill(out n.Pair); return n.Tag;", false)]
    [InlineData("int sum=0; for(int i=0;i<2;i++){Nested n; n.Pair.X=i; n.Pair.Y=i+1; n.Tag=2; sum+=Read(n);} return sum;", true)]
    [InlineData("int sum=0; for(int i=0;i<2;i++){Nested n; if(i==0)n.Pair.X=1; n.Pair.Y=2; n.Tag=3; sum+=Read(n);} return sum;", false)]
    public void Nested_leaf_transfers_keep_initialization_rules_across_joins_and_storage_restarts(string body, bool accepted)
    {
        var source = """
            struct Pair { public int X; public int Y; }
            struct Nested { public Pair Pair; public int Tag; }
            static class Program {
                static bool Test()=>true;
                static void Fill(out Pair value){value.X=3; value.Y=4;}
                static int Read(Nested value)=>value.Pair.X+value.Pair.Y+value.Tag;
                static int Main(){
            """ + body + "}}";
        var compilation = FrontendTests.Compile(source);
        Assert.Equal(accepted, compilation.Success);
        if (accepted) Assert.DoesNotContain(compilation.Diagnostics, d => d.Code == "SHP2001");
        else Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP2001");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Conditional_output_only_initializes_leaves_common_to_every_source(bool sameSource)
    {
        var location = new SourceLocation("output.sp", 1, 1);
        var a = new Slot(0, "a", TypeSymbol.Int, location);
        var b = new Slot(1, "b", TypeSymbol.Int, location);
        var output = new Place(a, [], Alternatives: [new(a, []), new(sameSource ? a : b, [])]);
        var setter = new FunctionSymbol(1, "Set", "Program", TypeSymbol.Void,
            [new(0, "value", TypeSymbol.Int, location, ParameterMode.Out)], location);
        var main = new FunctionSymbol(0, "Main", "Program", TypeSymbol.Int, [], location);
        var block = new LirBlock(0) { Terminator = new LirReturn(Operand.From(a), location) };
        block.Instructions.Add(new LirCall(null, setter, [new(null, output)], location));
        var diagnostics = new DiagnosticBag();
        DefiniteAssignment.Check(new([new(main, [a, b], [block])], main, []), diagnostics);
        if (sameSource) Assert.Empty(diagnostics.Items);
        else Assert.Contains(diagnostics.Items, d => d.Code == "SHP2001");
    }
}
