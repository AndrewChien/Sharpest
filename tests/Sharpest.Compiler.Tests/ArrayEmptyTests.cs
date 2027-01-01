using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ArrayEmptyTests
{
    private static string Source(string body, string types = "", string members = "", string imports = "using System;") =>
        imports + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in new[] { "byte", "sbyte", "short", "ushort", "char", "bool", "int", "uint", "long", "ulong", "nint", "nuint", "float", "double", "int?", "int[]", "string", "Func<int>" })
            yield return [type, Source($"{type}[] data=Array.Empty<{type}>();return data.Length==0?7:0;"), 0];
        yield return ["copy_struct", Source("Row[] data=Array.Empty<Row>();return data.Length==0?7:0;", "struct Row{public int Key;public long A,B,C,D;}"), 0];
        yield return ["record", Source("Row[] data=Array.Empty<Row>();return data.Length==0?7:0;", "readonly record struct Row(int Value);"), 0];
        yield return ["owned_class", Source("Owner[] data=Array.Empty<Owner>();return data.Length==0?7:0;", "class Owner{public int Value;public Owner(int value){int zero=0;Value=value/zero;}}"), 0];
        yield return ["owned_struct", Source("Owner[] data=Array.Empty<Owner>();return data.Length==0?7:0;", "struct Owner{public int[] Buffer;public Owner(){int zero=0;Buffer=new int[1/zero];}}"), 0];
        yield return ["unit", Source("Unit[] data=Array.Empty<Unit>();return data.Length==0?7:0;", "struct Unit{}"), 0];
        yield return ["type_alias", Source("int[] data=A.Empty<int>();return data.Length==0?7:0;", imports:"using A=System.Array;"), 0];
        yield return ["namespace_alias", Source("int[] data=S.Array.Empty<int>();return data.Length==0?7:0;", imports:"using S=System;"), 0];
        yield return ["static_import", Source("int[] data=Empty<int>();return data.Length==0?7:0;", imports:"using static System.Array;"), 0];
        yield return ["global_qualified", Source("int[] data=global::System.Array.Empty<int>();return data.Length==0?7:0;", imports:""), 0];
        yield return ["method_group", Source("Func<int[]> make=Array.Empty<int>;int[] first=make();int[] second=make();return first.Length==0&&second.Length==0?7:0;"), 0];
        yield return ["generic_caller", Source("Owner[] data=Make<Owner>();return data.Length==0?7:0;", "class Owner{public int Value;}", "static T[] Make<T>()=>Array.Empty<T>();"), 0];
        yield return ["field_and_return", Source("Holder holder=new(){Data=Make()};int[] moved=holder.Data;return moved.Length==0?7:0;", "struct Holder{public int[] Data;}", "static int[] Make()=>Array.Empty<int>();"), 0];
        yield return ["replace_and_drop", Source("int[] data=[7];data=Array.Empty<int>();return data.Length==0?7:0;"), 1];
        yield return ["readonly_view", Source("int[] data=Array.Empty<int>();ReadOnlySpan<int> view=data;return view.Length==0&&view.IndexOf(7)==-1?7:0;"), 0];
        yield return ["empty_foreach", Source("int[] data=Array.Empty<int>();int calls=0;foreach(int value in data)calls++;return calls==0?7:0;"), 0];
        yield return ["source_type_shadow", "using System;static class Array{public static T[] Empty<T>()where T:unmanaged=>new T[1];}static class Program{static int Main(){int[] data=Array.Empty<int>();return data.Length==1?7:0;}}", 1];
        yield return ["source_system_type_shadow", "namespace System{public static class Array{public static T[] Empty<T>()where T:unmanaged=>new T[1];}}static class Program{static int Main(){int[] data=System.Array.Empty<int>();return data.Length==1?7:0;}}", 1];
        yield return ["source_namespace_shadow", "namespace System.Array{static class Reader{public static int Read()=>7;}}static class Program{static int Main()=>System.Array.Reader.Read();}", 0];
        yield return ["local_value_shadow", Source("Reader Array=default;return Array.Empty(3);", "struct Reader{public readonly int Empty(int value)=>value+4;}"), 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Empty_arrays_match_common_csharp_and_only_allocate_explicit_inputs(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("int[] data=Array.Empty();return 7;")]
    [InlineData("int[] data=Array.Empty<int>(0);return 7;")]
    [InlineData("int[] data=Array.Empty<int,long>();return 7;")]
    [InlineData("int[] data=Array.Missing<int>();return 7;")]
    public void Missing_type_arguments_and_unknown_shapes_are_rejected(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP1002");
    }

    [Fact]
    public void Zero_length_does_not_relax_ownership_after_a_move()
    {
        var compilation = FrontendTests.Compile(Source("int[] data=Array.Empty<int>();int[] moved=data;return data.Length+moved.Length;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "OWN2001");
    }

    [Theory]
    [InlineData("global using A=System.Array;", "A.Empty<int>()")]
    [InlineData("global using static System.Array;", "Empty<int>()")]
    [InlineData("global using System;", "Array.Empty<int>()")]
    public void Global_imports_resolve_the_facade_across_source_files(string imports, string call)
    {
        foreach (var reverse in new[] { false, true })
        {
            var files = new[] { new SourceFile("imports.sp", imports), new SourceFile("main.sp", "static class Program{static int Main(){int[] data=" + call + ";return data.Length==0?7:0;}}") };
            var compilation = Compilation.Create(reverse ? files.Reverse().ToArray() : files);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(0, result.AllocationCount);
            Assert.Equal(0, result.DropCount);
            compilation.EmitLlvm();
        }
    }

    [Theory]
    [InlineData("Span<int>", "SHP3038")]
    [InlineData("System.Collections.Generic.List<int>", "SHP3012")]
    public void Empty_factory_does_not_bypass_array_element_restrictions(string type, string code)
    {
        var compilation = FrontendTests.Compile(Source($"var data=Array.Empty<{type}>();return data.Length;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Empty_temporary_owner_cannot_back_an_escaping_view()
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<int> data=Array.Empty<int>();return data.Length;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3013");
    }

    [Fact]
    public void Empty_owned_arrays_can_be_consumed_without_element_construction_or_drops()
    {
        var compilation = FrontendTests.Compile(Source("Owner[] data=Array.Empty<Owner>();var iterator=data.IntoIter();foreach(Owner value in iterator)return 1;return 7;", "class Owner{public int Value;public Owner(int value){Value=value;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        compilation.EmitLlvm();
    }

    [Fact]
    public void Facade_is_not_injected_without_an_Array_identifier()
    {
        var compilation = FrontendTests.Compile("static class Program{static int Main()=>7;}");
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.FullName == "System.Array");
    }

    [WindowsTheory]
    [InlineData(true)]
    public async Task Native_short_combination_matches(bool optimize)
    {
        var cases = Values().Select(entry => (string)entry[1]).ToArray();
        var definitions = string.Concat(cases.Select((source, index) => "namespace Case" + index + "{" + source.Replace("static int Main()", "public static int Run()") + "}"));
        var source = definitions + "static class Entry{static int Main(){" + string.Concat(cases.Select((_, index) => $"if(Case{index}.Program.Run()!=7)return {index+1};")) + "return 0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "array-empty.exe"), optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [WindowsTheory]
    [InlineData("int[] data=Array.Empty<int>();return data[0];")]
    public async Task Native_empty_array_keeps_bounds_checks(string body)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "empty-bounds.exe"), true);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
