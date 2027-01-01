using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DropStateTests
{
    private static string Source(string body, string methods = "") =>
        "using System;using System.Collections.Generic;"+
        "class R:IDisposable{public int Tag=7;public void Dispose(){if(Tag!=7)_=Program.Crash();}}"+
        "struct Holder{public R? Item;}static class Program{public static int Crash(){int zero=0;return 1/zero;}"+
        "static void Consume(R value){}static void Make(out R value){value=new R();}"+
        methods+"public static int Main(){"+body+"}}";

    [Theory]
    [InlineData("R value;return 7;", 0, 0)]
    [InlineData("R first=new();R second=first;return 7;", 1, 1)]
    [InlineData("using R value=new();value.Dispose();return 7;", 1, 1)]
    [InlineData("R? value=null;value?.Dispose();return 7;", 0, 0)]
    [InlineData("Consume(new R());return 7;", 0, 1)]
    [InlineData("List<R> values=new(1);values.Add(new R());return 7;", 0, 2)]
    public void Whole_moves_and_consumption_omit_proven_empty_drop_calls(string body, int mainDrops, int allocations)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        var main = compilation.Lir!.Functions.Single(function => function.Symbol.Name == "Main");
        Assert.Contains(main.Blocks.SelectMany(block => block.Instructions), instruction => instruction is LirDrop or LirStorageDead);
        var ir = compilation.EmitLlvm();
        Assert.Equal(mainDrops, Calls(Function(ir, main.Symbol.Id), "@sharpest_drop_type"));
        if (body.StartsWith("Consume(", StringComparison.Ordinal))
        {
            var consume = compilation.Lir.Functions.Single(function => function.Symbol.Name == "Consume");
            Assert.Equal(1, Calls(Function(ir, consume.Symbol.Id), "@sharpest_drop_type"));
        }
        Assert.Equal(ir, compilation.EmitLlvm());
    }

    [Theory]
    [InlineData(false, 2)] [InlineData(true, 2)]
    public void Joins_keep_a_drop_when_any_incoming_path_can_still_own(bool consume, int drops)
    {
        var compilation = FrontendTests.Compile(Source($"Work({(consume ? "true" : "false")});return 7;",
            "static void Work(bool consume){R value=new();if(consume)value.Dispose();}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(1, result.Events.Count(value => value.StartsWith("dispose:")));
        var work = compilation.Lir!.Functions.Single(function => function.Symbol.Name == "Work");
        Assert.Equal(drops, Calls(Function(compilation.EmitLlvm(), work.Symbol.Id), "@sharpest_drop_type"));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Consuming_on_both_branches_omits_the_join_cleanup(bool first)
    {
        var compilation = FrontendTests.Compile(Source($"Work({(first ? "true" : "false")});return 7;",
            "static void Work(bool first){R value=new();if(first)value.Dispose();else value.Dispose();}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(1, compilation.InterpretWithResources().DropCount);
        var work = compilation.Lir!.Functions.Single(function => function.Symbol.Name == "Work");
        Assert.Equal(2, Calls(Function(compilation.EmitLlvm(), work.Symbol.Id), "@sharpest_drop_type"));
    }

    [Theory]
    [InlineData("Holder holder;holder.Item=new R();return 7;", 1)]
    [InlineData("R value;Make(out value);return 7;", 1)]
    [InlineData("R original=new();R moved=original;Make(out original);return 7;", 2)]
    [InlineData("for(int i=0;i<3;i++){R value=new();if(i!=1)value.Dispose();}return 7;", 3)]
    [InlineData("Holder holder=new(){Item=new R()};R? moved=holder.Item;return 7;", 1)]
    public void Partial_field_writes_out_reinitialization_and_loops_keep_owned_cleanup(string body, int allocations)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(allocations, result.Events.Count(value => value.StartsWith("dispose:")));
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void Reference_writes_restore_cleanup_for_every_possible_empty_root(bool first)
    {
        var compilation = FrontendTests.Compile(Source(
            "R? left=null;R? right=null;"+$"ref R? selected=ref({(first ? "true" : "false")}?ref left:ref right);"+
            "Refill(ref selected);return 7;", "static void Refill(ref R? value){value=new R();}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(1, result.DropCount);
        var main = compilation.Lir!.Functions.Single(function => function.Symbol.Name == "Main");
        Assert.Equal(2, Calls(Function(compilation.EmitLlvm(), main.Symbol.Id), "@sharpest_drop_variant"));
    }

    [WindowsTheory] [InlineData(false, false)] [InlineData(true, true)]
    public async Task Native_branch_loop_and_reference_writes_preserve_cleanup(bool optimize, bool panic)
    {
        var compilation = FrontendTests.Compile(Source(
            panic ? "R? value=null;Refill(ref value);return 7;" :
            "Work(true);Work(false);R value;Make(out value);Holder holder;Fill(out holder);"+
            "for(int i=0;i<3;i++){R item=new();if(i!=1)item.Dispose();}return 7;",
            "static void Work(bool consume){R value=new();if(consume)value.Dispose();}"+
            "static void Fill(out Holder value){value=new(){Item=new R()};}"+
            "static void Refill(ref R? value){value=new R(){Tag=0};}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "drop-state.exe"), optimize);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }

    private static string Function(string ir, int id)
    {
        var name = ir.IndexOf($" @s{id}(", StringComparison.Ordinal);
        var start = ir.LastIndexOf("define internal ", name, StringComparison.Ordinal);
        var end = ir.IndexOf("\n}", name, StringComparison.Ordinal);
        return ir[start..end];
    }

    private static int Calls(string body, string target) =>
        body.Split('\n').Count(line => line.Contains("call void "+target, StringComparison.Ordinal));
}
