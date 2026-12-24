using System.Text.RegularExpressions;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MultiInputBorrowTests
{
    [Theory]
    [InlineData("int a=1; int b=2; ref int r=ref Second(ref a,ref b); b=4; return r;", "OWN2002")]
    [InlineData("int a=1; int b=2; ref int parent=ref b; ref int r=ref Second(ref a,ref parent); parent++; return r;", "OWN2002")]
    [InlineData("int a=1; int b=2; ref int r=ref Second(ref a,ref b); for(int i=0;i<3;i++) { b++; } return r;", "OWN2002")]
    [InlineData("Node a=MakeNode(1); Node b=MakeNode(2); ref Node r=ref NodeSecond(ref a,ref b); Node moved=b; return r.Value;", "OWN2002")]
    [InlineData("Node a=MakeNode(1); Node b=MakeNode(2); ref readonly Node r=ref FrozenNodeSecond(in a,in b); r.Value=7; return 0;", "SHP3006")]
    [InlineData("Node a=MakeNode(1); Node b=MakeNode(2); ref readonly Node r=ref FrozenNodeSecond(in a,in b); Node moved=r; return moved.Value;", "OWN2003")]
    [InlineData("Node a=MakeNode(1); return FrozenNodeSecond(in a,MakeNode(7)).Value;", "SHP3010")]
    [InlineData("return FrozenSecond(MakeNode(1),7);", "SHP3010")]
    [InlineData("int n=1; return Second(ref n,ref n);", "OWN2002")]
    [InlineData("int n=1; return ReadSecond(in Second(ref n,ref n),in n);", "OWN2002")]
    public void Multiple_inputs_preserve_call_and_result_permissions(string body, string code) =>
        Reject(BorrowReturnCases.Source(body), code);

    [Theory]
    [InlineData("int[] a=Make(1); int[] b=Make(7); var s=Second(a,b); b=Make(4); return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b=Make(7); var s=Second(a,b); b[0]=4; return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); var s=Second(a,new int[] { 7,8,9 }); return s[0];", "SHP3010")]
    [InlineData("int[] a=Make(1); var s=Second(a,a); return s[0];", "OWN2002")]
    [InlineData("int[] a=Make(1); int[] b=Make(7); var s=ReadSecond(a,b); s[0]=4; return 0;", "SHP3006")]
    public void View_results_borrow_only_the_selected_input_but_check_all_arguments(string body, string code) =>
        Reject(SpanCases.Source(body), code);

    [Theory]
    [InlineData("static ref int Bad(ref Node auxiliary,ref int target) => ref auxiliary;", "SHP1004")]
    [InlineData("static ref int Bad(ref Node auxiliary,ref int target) { Node old=auxiliary; return ref target; }", "OWN2001")]
    [InlineData("static ref int Bad(ref Owner auxiliary,ref int target) { Node old=auxiliary.Child; return ref target; }", "OWN2001")]
    [InlineData("static ref int Bad(ref int auxiliary,in int target) => ref target;", "SHP3006")]
    [InlineData("static ref int Bad(ref int auxiliary,int target) => ref target;", "SHP3010")]
    [InlineData("static ref int Bad(ref int auxiliary,ref int target,bool choose) { int local=7; if(choose) return ref target; return ref local; }", "SHP3010")]
    [InlineData("static ref int Bad(ref int a,ref int b) => ref Bad(ref b,ref a);", "SHP3010")]
    public void Auxiliary_inputs_still_obey_restoration_readonly_and_escape_rules(string declaration, string code) =>
        Reject(BorrowReturnCases.Source("return 0;").Replace("public static int Main()", declaration + "\npublic static int Main()"), code);

    [Fact]
    public void Source_indices_follow_mutual_recursion_and_argument_permutations()
    {
        var compilation = FrontendTests.Compile(BorrowReturnCases.Source("return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        foreach (var (name, index) in new[] { ("First", 0), ("Second", 1), ("MultiA", 1), ("MultiB", 0), ("BranchSecond", 1) })
        {
            var source = Assert.Single(compilation.Hir!.Functions.Single(f => f.Symbol.Name == name).Symbol.BorrowReturnSources);
            Assert.Equal(index, source.ParameterIndex);
            Assert.Empty(source.Fields);
        }
    }

    [Fact]
    public void Multi_candidate_inference_never_exposes_a_single_source_to_lowering()
    {
        const string source = """
            struct Pair { public int X; public int Y; }
            static class Program
            {
                static ref int Select(ref Pair a,ref Pair b,bool choose) { if(choose) return ref b.Y; return ref a.X; }
                static ref int Forward(ref Pair a,ref Pair b,bool choose) => ref Select(ref b,ref a,choose);
                static int Main() => 0;
            }
            """;
        var compilation = Reject(source, "SHP3011");
        Assert.Null(compilation.Lir);
        foreach (var name in new[] { "Select", "Forward" })
        {
            var function = compilation.Hir!.Functions.Single(f => f.Symbol.Name == name).Symbol;
            Assert.Null(function.BorrowReturn);
            Assert.Equal([0, 1], function.BorrowReturnSources.Select(s => s.ParameterIndex));
            Assert.Equal(name == "Select" ? ["X", "Y"] : new[] { "Y", "X" },
                function.BorrowReturnSources.Select(s => Assert.Single(s.Fields).Name));
        }
    }

    [Fact]
    public void Candidate_deduplication_compares_paths_structurally()
    {
        var returns = string.Join(" ", Enumerable.Range(0, 80).Select(i => $"if(n=={i}) return ref p.X;"));
        var compilation = FrontendTests.Compile("struct Pair { public int X; } static class Program { " +
            $"static ref int Repeated(ref Pair p,ref int auxiliary,int n) {{ {returns} return ref p.X; }} static int Main()=>0; }}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Single(compilation.Hir!.Functions.Single(f => f.Symbol.Name == "Repeated").Symbol.BorrowReturnSources);
    }

    [Fact]
    public void Every_candidate_is_checked_for_temporary_escape_even_before_dynamic_lowering_is_available()
    {
        const string declaration = """
            static ref readonly int Select(in Node a,in Node b,bool choose) { if(choose) return ref a.Value; return ref b.Value; }
            """;
        var compilation = Reject(BorrowReturnCases.Source("Node n=MakeNode(1); return Select(in n,MakeNode(7),true);")
            .Replace("public static int Main()", declaration + "\npublic static int Main()"), "SHP3010");
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3011");
        Assert.Null(compilation.Lir);
    }

    [Fact]
    public void Recursive_path_expansion_is_bounded_without_truncating_a_contract() => Reject("""
        class Link { public Link Next; }
        static class Program
        {
            static ref Link Walk(ref Link node,bool stop) { if(stop) return ref node; return ref Walk(ref node.Next,stop); }
            static int Main() => 0;
        }
        """, "SHP3011");

    [Fact]
    public void Only_returned_inputs_lose_nocapture_and_root_handle_inputs_use_the_correct_abi()
    {
        var compilation = FrontendTests.Compile(BorrowReturnCases.Source("return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLlvm();
        foreach (var name in new[] { "First", "Second", "FrozenNodeSecond", "FrozenFieldSecond" })
        {
            var function = compilation.Hir!.Functions.Single(f => f.Symbol.Name == name).Symbol;
            var signature = Regex.Match(ir, $@"^define internal ptr @s{function.Id}\([^\r\n]+", RegexOptions.Multiline).Value;
            Assert.NotEmpty(signature);
            var parameters = signature.Split('(')[1].Split(',');
            var index = function.BorrowReturn!.ParameterIndex;
            Assert.DoesNotContain("nocapture", parameters[index]);
            Assert.Contains("nocapture", parameters[1 - index]);
            if (name == "FrozenNodeSecond")
            {
                Assert.True(function.PassesObjectPayload(0));
                Assert.False(function.PassesObjectPayload(1));
            }
            if (name == "FrozenFieldSecond") Assert.True(function.PassesObjectPayload(1));
        }
    }

    private static Compilation Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
        return compilation;
    }
}
