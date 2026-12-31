using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RuntimeDependencyTests
{
    private const string Imports = "using System;using Sharpest.CompilerServices;";
    private const string View = "[return:BorrowedFrom(\"input\")]delegate ReadOnlySpan<T> View<T>(ReadOnlySpan<T> input)where T:unmanaged;";
    private const string ViewBody = "Span<int> values=stackalloc int[]{3,7};View<int> callback=static input=>input.Slice(1);var selected=callback(values);";
    private static string Source(string declarations, string body, string methods = "") =>
        Imports + declarations + "static class Program{public static int Main(){" + body + "}" + methods + "}";

    public static IEnumerable<object[]> Metadata()
    {
        yield return [Source("", "return 7;")];
        foreach (var attribute in new[] { "BorrowedFrom", "BorrowedFromAttribute", "Sharpest.CompilerServices.BorrowedFrom", "global::Sharpest.CompilerServices.BorrowedFromAttribute" })
            yield return [Source("[return:" + attribute + "(\"value\")]delegate ref int Reference(ref int value);",
                "int value=7;Reference callback=static(ref int input)=>ref input;return callback(ref value);")];
        yield return [Source(View, ViewBody + "return selected[0];")];
        yield return [Source("interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"value\")]ref int Get(ref int value);}readonly struct Item:I{public ref int Get(ref int input)=>ref input;}",
            "Item item=new();int value=7;return Read(in item,ref value);",
            "static ref int Read<T>(in T item,ref int value)where T:I=>ref item.Get(ref value);")];
        yield return [Source("interface I{[ReadOnlyReceiver,BorrowedFrom(\"this\")]ReadOnlySpan<int> View{get;}}class Item:I{public int[] Values;[ReadOnlyReceiver]public ReadOnlySpan<int> View=>Values;}",
            "Item item=new(){Values=new int[]{7}};return Read(in item)[0];",
            "static ReadOnlySpan<int> Read<T>(in T item)where T:I=>item.View;")];
        yield return [Source("interface I{[ReadOnlyReceiver,BorrowedFrom(\"this\")]ReadOnlySpan<int> this[int start]{get;}}class Item:I{public int[] Values;[ReadOnlyReceiver]public ReadOnlySpan<int> this[int offset]{get{ReadOnlySpan<int> view=Values;return view.Slice(offset);}}}",
            "Item item=new(){Values=new int[]{3,7}};return Read(in item,1)[0];",
            "static ReadOnlySpan<int> Read<T>(in T item,int start)where T:I=>item[start];")];
    }

    [Theory]
    [MemberData(nameof(Metadata))]
    public void Metadata_contracts_do_not_load_text_runtime(string source)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        AssertRuntime(compilation, text: false, utf8: false);
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("string value=default;return value.ByteLength+7;", false)]
    [InlineData("var value=\"中\";return value.RuneCount+6;", false)]
    [InlineData("var value=$\"{7}\";return value.ByteLength+6;", false)]
    [InlineData("var value=string.FromUtf8(new byte[]{55}).Unwrap();return value.ByteLength+6;", true)]
    public void Real_string_uses_keep_their_runtime_dependencies(string body, bool utf8)
    {
        var compilation = FrontendTests.Compile(Source(View, body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        AssertRuntime(compilation, text: true, utf8);
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Runtime_dependencies_are_detected_across_source_files(bool reverse)
    {
        SourceFile[] sources = [new("contracts.sp", Imports + View),
            new("program.sp", "static class Program{static int Main(){var value=\"中\";return value.RuneCount+6;}}")];
        var compilation = Compilation.Create(reverse ? sources.Reverse().ToArray() : sources);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        AssertRuntime(compilation, text: true, utf8: false);
        Assert.Equal(7, compilation.Interpret());
    }

    [Theory]
    [InlineData("[return:BorrowedFrom(\"missing\")]delegate ref int Reference(ref int value);", "SHP3043")]
    [InlineData("[return:BorrowedFrom(string.FromUtf8(new byte[]{55}))]delegate ref int Reference(ref int value);", "SHP3043")]
    [InlineData("[Other(\"input\")]delegate int Reference(int value);", "SHP3058")]
    public void Skipping_attribute_dependencies_keeps_attribute_validation(string declaration, string code)
    {
        var compilation = FrontendTests.Compile(Source(declaration, "return 7;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Native_callbacks_work_with_and_without_runtime_text(bool optimize, bool text)
    {
        var compilation = FrontendTests.Compile(Source(View, ViewBody + (text
            ? "return selected[0]+(\"A\").ByteLength-1;" : "return selected[0];")));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        AssertRuntime(compilation, text, utf8: false);
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "callback.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    private static void AssertRuntime(Compilation compilation, bool text, bool utf8)
    {
        var paths = compilation.Hir!.Functions.Select(function => function.Symbol.Location.Path).ToArray();
        Assert.Equal(text, paths.Contains("<sharpest-runtime>/Text.sp"));
        Assert.Equal(utf8, paths.Contains("<sharpest-runtime>/Utf8.sp"));
    }
}
