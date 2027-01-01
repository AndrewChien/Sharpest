using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ScopedParameterTests
{
    private static string Source(string body, string members = "", string declarations = "") =>
        "using System;" + declarations + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["view", Source("int[] values=[3,4];return Sum(values);", "static int Sum(scoped ReadOnlySpan<int> values){int result=0;for(int i=0;i<values.Length;i++)result+=values[i];return result;}"), 1];
        yield return ["writable_view", Source("int[] values=[3];Set(values);return values[0];", "static void Set(scoped Span<int> values){values[0]=7;}"), 1];
        yield return ["stack", Source("Span<int> values=stackalloc int[]{7};return Read(values);", "static int Read(scoped ReadOnlySpan<int> values)=>values[0];"), 0];
        yield return ["in", Source("int value=7;return Read(in value);", "static int Read(scoped in int value)=>value;"), 0];
        yield return ["ref", Source("int value=3;Set(ref value);return value;", "static void Set(scoped ref int value){value+=4;}"), 0];
        yield return ["out", Source("Set(out int value);return value;", "static void Set(scoped out int value){value=7;}"), 0];
        yield return ["class", Source("Box value=new(){Value=7};return Read(in value);", "static int Read(scoped in Box value)=>value.Value;", "class Box{public int Value;}"), 1];
        yield return ["array", Source("int[] values=[7];return Read(in values);", "static int Read(scoped in int[] values)=>values[0];"), 1];
        yield return ["owned_restore", Source("Box value=new(){Value=3};Box previous=Replace(ref value);return previous.Value+value.Value;", "static Box Replace(scoped ref Box value){Box previous=value;value=new(){Value=4};return previous;}", "class Box{public int Value;}"), 2];
        yield return ["borrowed_value", Source("int[] values=[7];Reader reader=new(values);return Read(reader);", "static int Read(scoped Reader reader)=>reader.Data[0];", "readonly ref struct Reader{public readonly ReadOnlySpan<int> Data;public Reader(ReadOnlySpan<int> values){Data=values;}}"), 1];
        yield return ["local_alias", Source("int[] values=[7];return Read(values);", "static int Read(scoped ReadOnlySpan<int> values){ReadOnlySpan<int> copy=values;return copy[0];}"), 1];
        yield return ["independent_result", Source("int[] values=[7];ReadOnlySpan<int> result=Read(new int[]{3},values);return result[0];", "static ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> scratch,ReadOnlySpan<int> values)=>values;"), 2];
        yield return ["independent_reference", Source("int value=7;ref readonly int result=ref Read(3,in value);return result;", "static ref readonly int Read(scoped in int scratch,in int value)=>ref value;"), 0];
        yield return ["static_result", Source("ReadOnlySpan<int> result=Read(new int[]{3});return result[0];", "static ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> scratch)=>[7];"), 1];
        yield return ["generic", Source("return Read(7);", "static T Read<T>(scoped in T value)where T:unmanaged=>value;"), 0];
        yield return ["generic_owner", Source("Reader<int> reader=new();return reader.Read(7);", "", "struct Reader<T>where T:unmanaged{public readonly T Read(scoped in T value)=>value;}"), 0];
        yield return ["local", Source("static int Read(scoped in int value)=>value;return Read(7);"), 0];
        yield return ["generic_local", Source("static T Read<T>(scoped in T value)where T:unmanaged=>value;return Read(7);"), 0];
        yield return ["extension", Source("int value=7;return value.Read();", "", "static class Extensions{public static int Read(this scoped in int value)=>value;}"), 0];
        yield return ["optional_in", Source("return Read();", "static int Read(scoped in int value=7)=>value;"), 0];
        yield return ["params_prefix", Source("int start=3;return Read(in start,1,3);", "static int Read(scoped in int start,params int[] values){int result=start;for(int i=0;i<values.Length;i++)result+=values[i];return result;}"), 1];
        yield return ["constructor", Source("Box value=new(new int[]{7});return value.Value;", "", "class Box{public int Value;public Box(scoped ReadOnlySpan<int> values){Value=values[0];}}"), 2];
        yield return ["borrowed_constructor", Source("int[] values=[7];Reader reader=new(new int[]{3},values);return reader.Data[0];", "", "readonly ref struct Reader{public readonly ReadOnlySpan<int> Data;public Reader(scoped ReadOnlySpan<int> scratch,ReadOnlySpan<int> values){Data=values;}}"), 2];
        yield return ["static_constructor", Source("Reader reader=new(new int[]{3});return reader.Data[0];", "", "readonly ref struct Reader{public readonly ReadOnlySpan<int> Data;public Reader(scoped ReadOnlySpan<int> scratch){Data=[7];}}"), 1];
        yield return ["borrowed_delegate", Source("Read read=First;int[] values=[7];ReadOnlySpan<int> result=read(new int[]{3},values);return result[0];", "static ReadOnlySpan<int> First(scoped ReadOnlySpan<int> scratch,ReadOnlySpan<int> values)=>values;", "[return:Sharpest.CompilerServices.BorrowedFrom(\"values\")]delegate ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> scratch,ReadOnlySpan<int> values);"), 2];
        yield return ["borrowed_interface", Source("Reader reader=new();int[] values=[7];ReadOnlySpan<int> result=Forward(in reader,values);return result[0];", "static ReadOnlySpan<int> Forward<T>(in T reader,ReadOnlySpan<int> values)where T:I=>reader.Read(new int[]{3},values);", "interface I{[Sharpest.CompilerServices.ReadOnlyReceiver][return:Sharpest.CompilerServices.BorrowedFrom(\"values\")]ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> scratch,ReadOnlySpan<int> values);}struct Reader:I{public readonly ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> scratch,ReadOnlySpan<int> values)=>values;}"), 2];
        yield return ["anonymous", Source("Read read=delegate(scoped in int value){return value;};return read(7);", "", "delegate int Read(scoped in int value);"), 0];
        yield return ["interface", Source("Reader reader=new();return Forward(in reader);", "static int Forward<T>(in T reader)where T:I=>reader.Read(7);", "interface I{[Sharpest.CompilerServices.ReadOnlyReceiver]int Read(scoped in int value);}struct Reader:I{public readonly int Read(scoped in int input)=>input;}"), 0];
        yield return ["method_group", Source("Read read=First;return read(new int[]{7});", "static int First(scoped ReadOnlySpan<int> values)=>values[0];", "delegate int Read(scoped ReadOnlySpan<int> values);"), 1];
        yield return ["explicit_lambda", Source("Read read=(scoped ReadOnlySpan<int> values)=>values[0];return read(new int[]{7});", "", "delegate int Read(scoped ReadOnlySpan<int> values);"), 1];
        yield return ["implicit_lambda", Source("Read read=values=>values[0];return read(new int[]{7});", "", "delegate int Read(scoped ReadOnlySpan<int> values);"), 1];
        yield return ["stricter_target", Source("Read read=First;int value=7;return read(in value);", "static int First(scoped in int value)=>value;", "delegate int Read(in int value);"), 0];
        yield return ["natural_lambda", Source("var read=(scoped ref int value)=>value+=4;int input=3;return read(ref input);"), 0];
        yield return ["natural_view", Source("var read=(scoped ReadOnlySpan<int> values)=>values[0];return read(new int[]{7});"), 1];
        yield return ["natural_identity", Source("var read=First;var other=(scoped ref int value)=>value;read=other;int input=7;return read(ref input);", "static int First(scoped ref int value)=>value;"), 0];
        yield return ["natural_generic", Source("return Forward(7);", "static T Forward<T>(T value)where T:unmanaged{var read=(scoped ref T input)=>input;return read(ref value);}"), 0];
        yield return ["natural_argument", Source("var read=Keep((scoped ref int value)=>value);int input=7;return read(ref input);", "static T Keep<T>(T value)=>value;"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Scoped_inputs_match_csharp_and_preserve_resource_counts(string name, string source, int allocations)
    {
        _=name;
        const string attributes="namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
        var expected=CSharpDifferentialTests.ExecuteCSharp(source,attributes);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("static int Read(scoped int value)=>value;","SHP3069")]
    [InlineData("static int Read(scoped int[] values)=>0;","SHP3069")]
    [InlineData("static int Read(scoped params int[] values)=>0;","SHP0001")]
    [InlineData("static int Read(scoped scoped ReadOnlySpan<int> values)=>0;",null)]
    [InlineData("static ref int Read(scoped ref int value)=>ref value;","SHP3010")]
    [InlineData("static ref readonly int Read(scoped in int value)=>ref value;","SHP3010")]
    [InlineData("static ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> values)=>values;","SHP3010")]
    [InlineData("static ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> values){ReadOnlySpan<int> copy=values;return copy;}","SHP3010")]
    [InlineData("static ReadOnlySpan<int> Read(bool flag,scoped ReadOnlySpan<int> values)=>flag?values:[7];","SHP3010")]
    [InlineData("static ReadOnlySpan<int> Read(bool flag,scoped ReadOnlySpan<int> values)=>flag switch{true=>values,false=>[7]};","SHP3010")]
    [InlineData("static ReadOnlySpan<int> Read(scoped ReadOnlySpan<int> values)=>Forward(values);static ReadOnlySpan<int> Forward(ReadOnlySpan<int> input)=>input;","SHP3010")]
    [InlineData("static ref readonly T Read<T>(scoped in T value)where T:unmanaged=>ref value;","SHP3010")]
    [InlineData("static ref int Read(scoped ref Box value)=>ref value.Value;","SHP3010")]
    public void Scoped_inputs_cannot_escape_through_returns_or_aliases(string members,string? code)
    {
        var compilation=FrontendTests.Compile(Source("return 0;",members,"class Box{public int Value;}"));
        Assert.False(compilation.Success);
        if(code is not null)Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("delegate int Read(scoped in int value);", "Read read=First;return 0;", "static int First(in int value)=>value;")]
    [InlineData("delegate int Read(scoped in int value);", "Read read=(in int value)=>value;return 0;", "")]
    [InlineData("interface I{int Read(scoped in int value);}struct Reader:I{public int Read(in int value)=>value;}", "return 0;", "")]
    [InlineData("readonly ref struct Reader{public readonly ReadOnlySpan<int> Data;public Reader(scoped ReadOnlySpan<int> input){Data=input;}}", "return 0;", "")]
    [InlineData("[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]delegate ref readonly int Read(scoped in int value);", "return 0;", "")]
    [InlineData("interface I{[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]ref readonly int Read(scoped in int value);}", "return 0;", "")]
    [InlineData("[return:Sharpest.CompilerServices.BorrowedFrom(\"value\")]delegate ref int Read(ref int value);", "Read read=(scoped ref int value)=>ref value;return 0;", "")]
    [InlineData("", "return 0;", "static int Read(scoped in int value)=>value;static int Read(in int value)=>value;")]
    [InlineData("", "var read=Keep((scoped ref int value)=>value,(ref int value)=>value);return 0;", "static T Keep<T>(T left,T right)=>left;")]
    public void Static_contracts_and_borrowed_fields_respect_scoped(string declarations, string body, string members)
    {
        var compilation=FrontendTests.Compile(Source(body,members,declarations));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Scope_contracts_are_erased_before_llvm_and_preserve_layout()
    {
        var source=Source("int[] values=[7];return Read(values);", "static int Read(scoped ReadOnlySpan<int> values)=>values[0];");
        var scoped=FrontendTests.Compile(source);
        var ordinary=FrontendTests.Compile(source.Replace("scoped ",""));
        Assert.True(scoped.Success,string.Join("\n",scoped.Diagnostics));
        Assert.True(ordinary.Success,string.Join("\n",ordinary.Diagnostics));
        Assert.Equal(ordinary.EmitLlvm(),scoped.EmitLlvm());
        var natural=FrontendTests.Compile(Source("var read=(scoped ref int value)=>value;int input=7;return read(ref input);"));
        Assert.True(natural.Success,string.Join("\n",natural.Diagnostics));
        var callback=Assert.Single(natural.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>());
        Assert.Equal(8,TargetLayout.Get(callback).Size);
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_scoped_calls_use_existing_borrowed_abi(bool optimize)
    {
        var source=Source("int value=3;var set=(scoped ref int input)=>input+=4;Read read=First;Span<int> stack=stackalloc int[]{7};return set(ref value)==7&&ReadValue<int>(in value)==7&&read(stack)==7?0:1;",
            "static int First(scoped ReadOnlySpan<int> values)=>values[0];static T ReadValue<T>(scoped in T value)where T:unmanaged=>value;",
            "delegate int Read(scoped ReadOnlySpan<int> values);");
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"scoped.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
