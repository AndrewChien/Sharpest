using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StorageLifetimeTests
{
    public static IEnumerable<object[]> Paths()
    {
        yield return Path("declaration-group", "int first=1, second=2; int last=first+second; return last;",
            [], ["last", "second", "first"]);
        yield return Path("nested-siblings", "int outer=1; { int value=2; } { int value=3; } return outer;",
            [], ["value", "value", "outer"]);
        yield return Path("early-return", "int outer=1; { int inner=2; if(Test()) return inner; int after=3; } return outer;",
            [true], ["inner", "outer"]);
        yield return Path("branch-fallthrough", "int outer=1; { int inner=2; if(Test()) return inner; int after=3; } return outer;",
            [false], ["after", "inner", "outer"]);
        yield return Path("both-branches-return-true", "int outer=1; if(Test()) { int first=2; return first; } else { int second=3; return second; }",
            [true], ["first", "outer"]);
        yield return Path("both-branches-return-false", "int outer=1; if(Test()) { int first=2; return first; } else { int second=3; return second; }",
            [false], ["second", "outer"]);
        yield return Path("for-break", "int result=0; for(int index=0;index<3;index++) { int iteration=index; { int nested=iteration; break; } } return result;",
            [true], ["nested", "iteration", "index", "result"]);
        yield return Path("for-continue", "int result=0; for(int index=0;index<2;index++) { int iteration=index; { int nested=iteration; continue; } } return result;",
            [true, true, false], ["nested", "iteration", "nested", "iteration", "index", "result"]);
        yield return Path("for-normal-exit", "int result=0; for(int index=0;index<3;index++) { int iteration=index; result+=iteration; } return result;",
            [true, false], ["iteration", "index", "result"]);
        yield return Path("for-zero-iterations", "for(int index=0;index<3;index++) { int iteration=index; } return 0;",
            [false], ["index"]);
        yield return Path("while-continue", "int result=0; while(Test()) { int iteration=result; result++; continue; } return result;",
            [true, true, false], ["iteration", "iteration", "result"]);
        yield return Path("nested-loops", "for(int first=0;first<2;first++) { int outer=first; for(int second=0;second<3;second++) { int inner=second; break; } continue; } return 0;",
            [true, true, true, true, false], ["inner", "second", "outer", "inner", "second", "outer", "first"]);
        yield return Path("return-from-loop", "int outer=0; for(int index=0;index<3;index++) { int inner=index; return inner; } return outer;",
            [true], ["inner", "index", "outer"]);
        yield return Path("unreachable-declaration", "int live=1; return live; int unreachable=2;", [], ["live"]);
        yield return Path("switch-break", "int outer=1; switch(1) { default: { int inner=2; break; } } return outer;", [], ["inner","outer"]);
        yield return Path("switch-return", "int outer=1; switch(1) { default: { int inner=2; return inner; } }", [], ["inner","outer"]);
        yield return Path("switch-continue", "int result=0; for(int index=0;index<2;index++) { int outer=index; switch(index) { default: { int inner=outer; continue; } } } return result;",
            [true,true,false], ["inner","outer","inner","outer","index","result"]);
        yield return Path("switch-case", "int outer=1; switch(1) { case 1: { int inner=2; break; } default: return 0; } return outer;", [true], ["inner","outer"]);
        yield return Path("switch-default", "int outer=1; switch(2) { case 1: return 0; default: { int inner=2; break; } } return outer;", [false], ["inner","outer"]);
        yield return Path("return-snapshot", "struct Value { public int Number; }",
            "Value outer=new() { Number=7 }; { Value inner=outer; return inner.Number; }", [], ["inner", "outer"]);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void Every_path_ends_source_storage_once_in_scope_order(string name, string source, bool[] choices, string[] expected)
    {
        _ = name;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var function = compilation.Lir!.Functions.Single(f => f.Symbol.Name == "Main");
        Assert.Equal(expected, Walk(function, choices));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Parameters_remain_live_until_either_return_path(bool early)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("parameters.sp", """
            static class Api
            {
                public static int Work(int parameter, bool choose)
                {
                    int outer=parameter;
                    {
                        int inner=outer;
                        if(choose) return inner;
                        int after=inner;
                    }
                    return outer;
                }
            }
            """));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var function = Assert.Single(compilation.Lir!.Functions);
        Assert.Equal(early ? ["inner", "outer", "choose", "parameter"] :
            new[] { "after", "inner", "outer", "choose", "parameter" }, Walk(function, [early]));
    }

    [Fact]
    public void Implicit_void_return_ends_locals_before_parameters()
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("void.sp",
            "static class Api { public static void Work(int parameter) { int local=parameter; } }"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(["local", "parameter"], Walk(Assert.Single(compilation.Lir!.Functions), []));
    }

    [Fact]
    public void Normal_block_exit_is_located_at_the_closing_brace()
    {
        var compilation = FrontendTests.Compile("""
            static class Program
            {
                static int Main()
                {
                    {
                        int local=1;
                    }
                    return 0;
                }
            }
            """);
        var dead = Assert.Single(compilation.Lir!.Functions.SelectMany(f => f.Blocks)
            .SelectMany(b => b.Instructions).OfType<LirStorageDead>());
        Assert.Equal(7, dead.Location.Line);
    }

    private static string[] Walk(LirFunction function, bool[] choices)
    {
        var decisions = new Queue<bool>(choices);
        var sourceSlots = function.Slots.Where(s => !s.Name.StartsWith("$t", StringComparison.Ordinal)).Select(s => s.Id).ToHashSet();
        var live = function.Slots.Where(s => s.IsParameter).Select(s => s.Id).ToHashSet();
        var ended = new List<string>();
        var blockId = 0;
        for (var steps=0; steps<100; steps++)
        {
            var block = function.Blocks[blockId];
            foreach (var instruction in block.Instructions)
            {
                foreach (var input in instruction.Inputs)
                    if (input.Slot is { } slot) RequireLive(slot);
                if (instruction is LirLoad load) RequireLive(load.Source.Root);
                if (instruction is LirStore store) RequireLive(store.Target.Root);
                if (instruction.Destination is { } destination) RequireLive(destination);
                switch (instruction)
                {
                    case LirStorageLive start: Assert.True(live.Add(start.Slot.Id), $"Already live: {start.Slot.Name}"); break;
                    case LirStorageDead end:
                        Assert.True(live.Remove(end.Slot.Id), $"Already dead: {end.Slot.Name}");
                        ended.Add(end.Slot.Name);
                        break;
                }
            }
            foreach (var input in block.Terminator.Inputs)
                if (input.Slot is { } slot) RequireLive(slot);
            switch (block.Terminator)
            {
                case LirGoto jump: blockId = jump.Target; break;
                case LirBranch branch:
                    var condition = branch.Condition.Slot is null ? branch.Condition.Constant != 0 : decisions.Dequeue();
                    blockId = condition ? branch.WhenTrue : branch.WhenFalse;
                    break;
                case LirReturn:
                    Assert.Empty(live);
                    Assert.Empty(decisions);
                    return ended.ToArray();
                default: throw new InvalidOperationException("Unexpected terminator.");
            }
        }
        throw new InvalidOperationException("Path did not return.");

        void RequireLive(Slot slot)
        {
            if (sourceSlots.Contains(slot.Id)) Assert.Contains(slot.Id, live);
        }
    }

    private static object[] Path(string name, string body, bool[] choices, string[] expected) =>
        Path(name, "", body, choices, expected);

    private static object[] Path(string name, string declarations, string body, bool[] choices, string[] expected) =>
        [name, declarations + (string)ProgramCases.Case(name, body, 0, "static bool Test() => true;")[1], choices, expected];
}
