using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConditionalDisposalTests
{
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;class R:IDisposable{public int Tag=7;public R? Child;public void Dispose(){if(Tag!=7)_=Program.Crash();}}"+
        types+"static class Program{public static int Crash(){int zero=0;return 1/zero;}"+
        "static R? Make(ref int calls,bool present){calls++;if(present)return new R();return null;}"+
        methods+"public static int Main(){"+body+"}}";

    [Theory]
    [InlineData("R? value=new R();value?.Dispose();return 7;", 1, 1)]
    [InlineData("R? value=null;value?.Dispose();return 7;", 0, 0)]
    [InlineData("R value=new();value?.Dispose();return 7;", 1, 1)]
    [InlineData("using R? value=new R();value?.Dispose();return 7;", 1, 1)]
    [InlineData("using R? value=null;value?.Dispose();return 7;", 0, 0)]
    [InlineData("R? value=new R();value?.Dispose();value=new R();value?.Dispose();return 7;", 2, 2)]
    [InlineData("int calls=0;Make(ref calls,true)?.Dispose();return calls+6;", 1, 1)]
    [InlineData("int calls=0;Make(ref calls,false)?.Dispose();return calls+6;", 0, 0)]
    [InlineData("Holder holder=new(){Item=new R()};holder.Item?.Dispose();return 7;", 2, 1,
        "class Holder{public R? Item;}")]
    [InlineData("Holder holder=new(){Item=new R()};holder.Item?.Dispose();return 7;", 1, 1,
        "struct Holder{public R? Item;}")]
    [InlineData("Release<R>(new R());return 7;", 1, 1, "",
        "static void Release<T>(T? value)where T:class,IDisposable{value?.Dispose();}")]
    [InlineData("Release<R>(null);return 7;", 0, 0, "",
        "static void Release<T>(T? value)where T:class,IDisposable{value?.Dispose();}")]
    [InlineData("Box<int>? value=new Box<int>();value?.Dispose();return 7;", 1, 1,
        "class Box<T>:IDisposable where T:unmanaged{public void Dispose(){}}")]
    [InlineData("ReadOnly? value=new ReadOnly();value?.Dispose();return 7;", 1, 1,
        "class ReadOnly:IDisposable{[Sharpest.CompilerServices.ReadOnlyReceiver]public void Dispose(){}}")]
    public void Direct_conditional_disposal_consumes_the_owner_once(string body, int allocations, int disposals,
        string types = "", string methods = "")
    {
        var compilation = FrontendTests.Compile(Source(body, types, methods));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(disposals, result.Events.Count(value => value.StartsWith("dispose:")));
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("R? value=new R();value?.Dispose();return value is null?0:1;", "OWN2001")]
    [InlineData("R? value=null;value?.Dispose();return value is null?0:1;", "OWN2001")]
    [InlineData("R? value=new R();value?.Dispose();value?.Dispose();return 0;", "OWN2001")]
    [InlineData("R? value;value?.Dispose();return 0;", "SHP2001")]
    [InlineData("R?[] values={new R()};values[0]?.Dispose();return 0;", "SHP3014")]
    [InlineData("R? value=new R(){Child=new R()};value?.Child?.Dispose();return 0;", "SHP3014")]
    [InlineData("R value=new(){Child=new R()};value.Child?.Dispose();return 0;", "SHP3070")]
    [InlineData("return 0;", "SHP3006", "", "static void Bad(in R? value){value?.Dispose();}")]
    [InlineData("return 0;", "SHP3070", "class Bad:IDisposable{public void Dispose(){this?.Dispose();}}")]
    [InlineData("return 0;", "OWN2006",
        "class ReadOnly:IDisposable{[Sharpest.CompilerServices.ReadOnlyReceiver]public void Dispose(){}}",
        "static void Bad(in ReadOnly? value){value?.Dispose();}")]
    public void Conditional_disposal_preserves_move_and_borrow_boundaries(string body, string code,
        string types = "", string methods = "")
    {
        var compilation = FrontendTests.Compile(Source(body, types, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Ordinary_same_named_methods_remain_borrowing_conditional_calls()
    {
        var compilation = FrontendTests.Compile(Source("Plain? value=new Plain();value?.Dispose();return value?.Tag??0;",
            "class Plain{public int Tag;public void Dispose(){Tag=7;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.DropCount);
        Assert.DoesNotContain(result.Events, value => value.StartsWith("dispose:"));
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_disposes_nullable_results_and_fields_once(bool panic)
    {
        var compilation = FrontendTests.Compile(Source(
            panic ? "R? value=new R(){Tag=0};value?.Dispose();return 7;" :
            "int calls=0;Make(ref calls,true)?.Dispose();Make(ref calls,false)?.Dispose();"+
            "using R? value=new R();value?.Dispose();Holder holder=new(){Item=new R()};holder.Item?.Dispose();return calls+5;",
            "class Holder{public R? Item;}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "conditional-disposal.exe"), optimize:true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
