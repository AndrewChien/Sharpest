using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ScopedLocalTests
{
    private static string Source(string body, string members = "", string declarations = "") =>
        "using System;" + declarations + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["ref", Source("int value=3;scoped ref int alias=ref value;alias+=4;return alias;"), 0];
        yield return ["ref_var", Source("int value=3;scoped ref var alias=ref value;return alias+=4;"), 0];
        yield return ["readonly", Source("int value=7;scoped ref readonly int alias=ref value;return alias;"), 0];
        yield return ["readonly_var", Source("int value=7;scoped ref readonly var alias=ref value;return alias;"), 0];
        yield return ["span", Source("int[] values=[3];scoped Span<int> view=values;view[0]+=4;return view[0];"), 1];
        yield return ["readonly_span", Source("int[] values=[7];scoped ReadOnlySpan<int> view=values;return view[0];"), 1];
        yield return ["stack", Source("scoped Span<int> view=stackalloc int[]{7};return view[0];"), 0];
        yield return ["static", Source("scoped ReadOnlySpan<int> view=[7];return view[0];"), 0];
        yield return ["inferred", Source("int[] values=[7];ReadOnlySpan<int> input=values;scoped var view=input;return view[0];"), 1];
        yield return ["multiple", Source("int[] values=[7];scoped ReadOnlySpan<int> left=values,right=values;return left[0]+right[0];"), 1];
        yield return ["readonly_conversion", Source("Span<int> input=stackalloc int[]{7};scoped ReadOnlySpan<int> view=input;return view[0];"), 0];
        yield return ["sliced", Source("int[] values=[3,7];scoped ReadOnlySpan<int> view=values.AsSpan(1);return view[0];"), 1];
        yield return ["generic", Source("int value=7;return Read(in value);", "static T Read<T>(in T value)where T:unmanaged{scoped ref readonly T alias=ref value;return alias;}"), 0];
        yield return ["generic_owner", Source("Reader<int> reader=new();int value=7;return reader.Read(in value);", "", "struct Reader<T>where T:unmanaged{public readonly T Read(in T value){scoped ref readonly T alias=ref value;return alias;}}"), 0];
        yield return ["local_function", Source("static T Read<T>(in T value)where T:unmanaged{scoped ref readonly T alias=ref value;return alias;}int value=7;return Read(in value);"), 0];
        yield return ["lambda", Source("var read=(ref int value)=>{scoped ref int alias=ref value;return alias+=4;};int input=3;return read(ref input);"), 0];
        yield return ["call", Source("int input=3;scoped ref int alias=ref input;Set(ref alias);return alias;", "static void Set(scoped ref int value){value+=4;}"), 0];
        yield return ["returned_ref", Source("int value=7;scoped ref int alias=ref Select(ref value);return alias;", "static ref int Select(ref int value)=>ref value;"), 0];
        yield return ["conditional", Source("int left=7,right=3;bool select=true;scoped ref int alias=ref(select?ref left:ref right);return alias;"), 0];
        yield return ["field", Source("Box value=new(){Value=3};scoped ref int alias=ref value.Value;return alias+=4;", "", "class Box{public int Value;}"), 1];
        yield return ["borrowed_aggregate", Source("int[] values=[7];scoped Reader reader=new(values);return reader.Data[0];", "", "readonly ref struct Reader{public readonly ReadOnlySpan<int> Data;public Reader(ReadOnlySpan<int> data){Data=data;}}"), 1];
        yield return ["owned_restore", Source("Box value=new(){Value=3};scoped ref Box alias=ref value;Box previous=alias;alias=new(){Value=4};return previous.Value+alias.Value;", "", "class Box{public int Value;}"), 2];
        yield return ["last_use", Source("int[] values=[3];scoped ReadOnlySpan<int> view=values;int before=view[0];values=[4];return before+values[0];"), 2];
        yield return ["for_ref", Source("int value=3;for(scoped ref int alias=ref value;alias<7;alias++){}return value;"), 0];
        yield return ["for_span", Source("int[] values=[3];for(scoped Span<int> view=values;view[0]<7;view[0]++){}return values[0];"), 1];
        yield return ["independent_ref", Source("int value=7;return Select(ref value);", "static ref int Select(ref int value){scoped ref int alias=ref value;int copy=alias;return ref value;}"), 0];
        yield return ["independent_view", Source("int[] values=[7];ReadOnlySpan<int> result=Select(values);return result[0];", "static ReadOnlySpan<int> Select(ReadOnlySpan<int> values){scoped ReadOnlySpan<int> scratch=values;int copy=scratch[0];return values;}"), 1];
        yield return ["constructor", Source("Box value=new(new int[]{7});return value.Value;", "", "class Box{public int Value;public Box(scoped ReadOnlySpan<int> values){scoped var view=values;Value=view[0];}}"), 2];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Scoped_locals_match_csharp_and_preserve_resources(string name, string source, int allocations)
    {
        _ = name;
        var expected = CSharpDifferentialTests.ExecuteCSharp(source);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("scoped int value=7;return value;", "SHP3069")]
    [InlineData("scoped var value=7;return value;", "SHP3069")]
    [InlineData("scoped int[] values=[7];return values[0];", "SHP3069")]
    [InlineData("scoped Span<int> view;return 0;", "SHP3013")]
    [InlineData("int value=7;scoped ref int alias=value;return alias;", "SHP3008")]
    [InlineData("int value=7;for(scoped ref int alias=ref value;alias<8;alias++){}return alias;", "SHP1002")]
    [InlineData("int value=7;scoped ref readonly int alias=ref value;alias=3;return alias;", "SHP3006")]
    [InlineData("int value=7;scoped ref readonly int alias=ref value;ref int other=ref alias;return other;", "SHP3006")]
    [InlineData("int value=7;scoped ref int alias=ref value;value=3;return alias;", "OWN2002")]
    [InlineData("int[] values=[7];scoped ReadOnlySpan<int> view=values;values=[3];return view[0];", "OWN2002")]
    public void Invalid_declarations_and_conflicts_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static ref int Read(ref int input){scoped ref int value=ref input;return ref value;}")]
    [InlineData("static ref readonly int Read(in int input){scoped ref readonly int value=ref input;return ref value;}")]
    [InlineData("static ref int Read(ref int input){scoped ref int value=ref input;ref int alias=ref value;return ref alias;}")]
    [InlineData("static ref int Read(ref int input){scoped ref int value=ref input;return ref Forward(ref value);}static ref int Forward(ref int value)=>ref value;")]
    [InlineData("static ref int Read(bool flag,ref int input,ref int other){scoped ref int value=ref input;return ref(flag?ref value:ref other);}")]
    [InlineData("static ReadOnlySpan<int> Read(ReadOnlySpan<int> input){scoped ReadOnlySpan<int> value=input;return value;}")]
    [InlineData("static ReadOnlySpan<int> Read(ReadOnlySpan<int> input){scoped var value=input;ReadOnlySpan<int> alias=value;return alias;}")]
    [InlineData("static ReadOnlySpan<int> Read(ReadOnlySpan<int> input){scoped ReadOnlySpan<int> value=input;return Forward(value);}static ReadOnlySpan<int> Forward(ReadOnlySpan<int> value)=>value;")]
    [InlineData("static ReadOnlySpan<int> Read(bool flag,ReadOnlySpan<int> input){scoped ReadOnlySpan<int> value=input;return flag?value:[7];}")]
    [InlineData("static ReadOnlySpan<int> Read(bool flag,ReadOnlySpan<int> input){scoped ReadOnlySpan<int> value=input;return flag switch{true=>value,false=>[7]};}")]
    [InlineData("static ReadOnlySpan<int> Read(ReadOnlySpan<int> input){scoped ReadOnlySpan<int> value=input;return value.Slice(0);}")]
    [InlineData("static ref readonly T Read<T>(in T input)where T:unmanaged{scoped ref readonly T value=ref input;return ref value;}")]
    [InlineData("static ReadOnlySpan<int> Read(){scoped ReadOnlySpan<int> value=[7];return value;}")]
    [InlineData("static ref readonly int Read(ReadOnlySpan<int> input){scoped ReadOnlySpan<int> value=input;return ref value[0];}")]
    [InlineData("static ref int Read(ref Box input){scoped ref Box value=ref input;return ref value.Value;}")]
    public void Scoped_aliases_cannot_escape_even_from_otherwise_valid_inputs(string members)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", members, "class Box{public int Value;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3010");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Borrowed_constructor_fields_cannot_hide_scoped_locals()
    {
        var source = Source("return 0;", declarations: "readonly ref struct Reader{public readonly ReadOnlySpan<int> Data;public Reader(ReadOnlySpan<int> input){scoped ReadOnlySpan<int> value=input;Data=value;}}");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3010");
    }

    [Theory]
    [InlineData("scoped Reader value=new(input);return value;")]
    [InlineData("scoped Reader value=new(input);return value.Data;")]
    [InlineData("scoped ReadOnlySpan<int> value=input;return new Reader(value);")]
    public void Borrowed_aggregates_preserve_local_scope_through_fields_and_construction(string body)
    {
        var result = body.Contains("return value.Data;") ? "ReadOnlySpan<int>" : "Reader";
        var source = Source("return 0;", "static " + result + " Read(ReadOnlySpan<int> input){" + body + "}",
            "readonly ref struct Reader{public readonly ReadOnlySpan<int> Data;public Reader(ReadOnlySpan<int> input){Data=input;}}");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3010");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Scoped_locals_do_not_add_llvm_storage_or_instructions()
    {
        var source = Source("int[] values=[3];scoped Span<int> view=values;scoped ref int alias=ref view[0];alias+=4;return alias;");
        var scoped = FrontendTests.Compile(source);
        var ordinary = FrontendTests.Compile(source.Replace("scoped ", ""));
        Assert.True(scoped.Success, string.Join("\n", scoped.Diagnostics));
        Assert.True(ordinary.Success, string.Join("\n", ordinary.Diagnostics));
        Assert.Equal(ordinary.EmitLlvm(), scoped.EmitLlvm());
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_scoped_locals_use_existing_addresses_and_views(bool optimize)
    {
        var source = Source("int value=3;for(scoped ref int alias=ref value;alias<7;alias++){}scoped Span<int> view=stackalloc int[]{3,7};scoped ref int item=ref view[0];item+=4;return value==7&&Read(in item)==7&&view[1]==7?0:1;",
            "static T Read<T>(in T input)where T:unmanaged{scoped ref readonly T alias=ref input;return alias;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "scoped-locals.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
