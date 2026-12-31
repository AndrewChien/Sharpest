using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConditionalAccessTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        using System.Collections.Generic;
        class Leaf {
            public int Value;
            public Leaf? Child;
            public int Number{get;set;}
            public int Read(int add=0)=>Value+add;
            [Sharpest.CompilerServices.ReadOnlyReceiver]
            public int Peek(int add=0)=>Value+add;
            public void Put(int value){Value=value;}
            public Leaf Create(int value)=>new Leaf{Value=value};
            public int? Maybe(bool present){if(present)return Value;return null;}
            public ref int Alias()=>ref Value;
            public int this[int index]=>Value+index;
            public void Output(out int value){value=Value;}
            public int Ordered(int first=0,int second=0)=>Value+first*10+second;
            public Leaf Extract(){Leaf? result=Child;Child=null;return (Leaf)result;}
            public int Owned(Leaf other)=>Value+other.Value;
        }
        struct Counter{public int Value;public int Bump(){Value++;return Value;}}
        class Cell<T>{public T Value;public Cell(T value){Value=value;}}
        static class Extensions{
            public static int Twice(this int value,int factor=2)=>value*factor;
            public static T Identity<T>(this T value)=>value;
        }
        static class Program{
            static int Next(ref int count){count++;return 7;}
            static int Mark(ref int order,int n){order=order*10+n;return n;}
            static Leaf? Make(ref int count,bool present){count++;if(present)return new Leaf{Value=7};return null;}
            static int Reset(ref Leaf? value){value=null;return 0;}
            static T? Get<T>(in Cell<T>? value) where T:unmanaged=>value?.Value;
            static int Readonly(in Leaf? value)=>value?.Peek()??0;
        """ + extra + "public static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["missing_field", "Leaf? x=null;return x?.Value??7;", 7, 0];
        yield return ["field", "Leaf? x=new Leaf{Value=7};int y=x?.Value??0;return y+((Leaf)x).Value;", 14, 1];
        yield return ["receiver_once", "int count=0;int y=Make(ref count,true)?.Value??0;return y+count;", 8, 1];
        yield return ["receiver_once_empty", "int count=0;int y=Make(ref count,false)?.Value??6;return y+count;", 7, 0];
        yield return ["missing_void", "Leaf? x=null;int count=0;x?.Put(Next(ref count));return count+7;", 7, 0];
        yield return ["mutate", "Leaf? x=new Leaf();x?.Put(7);return ((Leaf)x).Value;", 7, 1];
        yield return ["copy_snapshot", "Counter? x=new Counter{Value=3};int y=x?.Bump()??0;return y*10+x.Value.Value;", 43, 0];
        yield return ["owned_result", "Leaf? x=new Leaf();Leaf? y=x?.Create(7);return y?.Value??0;", 7, 2];
        yield return ["nullable_result", "Leaf? x=new Leaf{Value=7};int? y=x?.Maybe(true);return y??0;", 7, 1];
        yield return ["nullable_result_empty", "Leaf? x=new Leaf{Value=7};return x?.Maybe(false)??7;", 7, 1];
        yield return ["chain", "Leaf? x=new Leaf{Child=new Leaf{Value=7}};return x?.Child?.Value??0;", 7, 2];
        yield return ["chain_empty", "Leaf? x=new Leaf();int count=0;int y=x?.Child?.Read(Next(ref count))??7;return y+count;", 7, 1];
        yield return ["property", "Leaf? x=new Leaf{Number=7};return x?.Number??0;", 7, 1];
        yield return ["indexer", "Leaf? x=new Leaf{Value=6};return x?[1]??0;", 7, 1];
        yield return ["array_index", "int[]? x=new int[]{3,7};return x?[1]??0;", 7, 1];
        yield return ["array_empty_skip", "int[]? x=null;int count=0;int y=x?[Next(ref count)]??7;return y+count;", 7, 0];
        yield return ["from_end", "int[]? x=new int[]{3,7};return x?[^1]??0;", 7, 1];
        yield return ["range", "int[]? x=new int[]{3,7};int[]? y=x?[1..];return ((int[])y)[0];", 7, 2];
        yield return ["view_chain", "int[]? x=new int[]{3,7};return x?.AsSpan().IndexOf(7)??0;", 1, 1];
        yield return ["list", "List<int>? x=new(2);x?.Add(7);return x?[0]??0;", 7, 1];
        yield return ["list_count", "List<int>? x=new(2){7};return x?.Count??0;", 1, 1];
        yield return ["list_remove", "List<int>? x=new(2){3,7};x?.RemoveAt(0);return x?[0]??0;", 7, 1];
        yield return ["reference_result", "Leaf? x=new Leaf{Value=7};int? y=x?.Alias();return y??0;", 7, 1];
        yield return ["extension_copy", "int? x=7;return x?.Twice()??0;", 14, 0];
        yield return ["generic_extension", "int? x=7;return x?.Identity<int>()??0;", 7, 0];
        yield return ["generic_owner", "Cell<int>? x=new Cell<int>(7);return Get(in x)??0;", 7, 1];
        yield return ["readonly", "Leaf? x=new Leaf{Value=7};return Readonly(in x);", 7, 1];
        yield return ["named_order", "Leaf? x=new Leaf{Value=1};int order=0;int? y=x?.Ordered(second:Mark(ref order,2),first:Mark(ref order,3));return order==23?(y??0):0;", 33, 1];
        yield return ["nonnullable", "Leaf x=new Leaf{Value=7};return x?.Value??0;", 7, 1];
        yield return ["empty_owned_result", "Leaf? x=null;Leaf? y=x?.Create(7);return y is null?7:0;", 7, 0];
        yield return ["discard_owned_result", "Leaf? x=new Leaf();x?.Create(7);return x?.Value??7;", 0, 2];
        yield return ["nested_arguments", "Leaf? x=new Leaf{Value=3};return x?.Read(x?.Peek()??0)??0;", 6, 1];
        yield return ["clear", "List<int>? x=new(2){7};x?.Clear();return (x?.Count??-1)+7;", 7, 1];
        yield return ["loop", "int sum=0;for(int i=0;i<3;i++){Leaf? x=null;if(i!=1)x=new Leaf{Value=i};sum+=x?.Read()??7;}return sum;", 9, 2];
        yield return ["view_mutation", "int[]? x=new int[]{3};x?.AsSpan().Fill(7);return ((int[])x)[0];", 7, 1];
        yield return ["extract_owner", "Leaf? x=new Leaf{Child=new Leaf{Value=7}};Leaf? y=x?.Extract();return (y?.Value??0)+(x?.Value??0);", 7, 2];
        yield return ["owned_argument_skip", "Leaf? x=null;return x?.Owned(new Leaf())??7;", 7, 0];
        yield return ["owned_argument", "Leaf? x=new Leaf();return x?.Owned(new Leaf{Value=7})??0;", 7, 2];
        yield return ["owning_element", "Leaf?[] values={new Leaf{Value=7}};return values[0]?.Peek()??0;", 7, 2];
        yield return ["readonly_element", "Leaf?[] values={new Leaf{Value=7}};ReadOnlySpan<Leaf?> view=values;return view[0]?.Peek()??0;", 7, 2];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, InstanceMethodTests.AttributeSupport));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("Leaf? x;return x?.Value??0;", "SHP2001")]
    [InlineData("Leaf? x=new Leaf();Leaf? y=x;return x?.Value??0;", "OWN2001")]
    [InlineData("Leaf? x=new Leaf{Child=new Leaf()};Leaf? y=x?.Child;return 0;", "SHP3014")]
    [InlineData("Leaf? x=new Leaf();Leaf? y=x?.Identity();return 0;", "SHP3014")]
    [InlineData("Leaf? x=new Leaf();x?.Put(Reset(ref x));return 0;", "OWN2002")]
    [InlineData("Leaf? x=new Leaf();int y=x?.Peek(Reset(ref x))??0;return y;", "OWN2002")]
    [InlineData("Leaf? x=null;x?.Output(out int y);return y;", "SHP2001")]
    [InlineData("int[]? x=new int[]{7};var y=x?.AsSpan();return 0;", "SHP3029")]
    [InlineData("int x=7;return x?.Twice()??0;", "SHP3029")]
    [InlineData("Leaf? x=null;x?.Value;return 0;", "SHP1004")]
    [InlineData("Leaf? x=null;x?.Value=7;return 0;", "SHP3029")]
    [InlineData("Leaf? x=null;int? y=(x?.Value=7);return 0;", "SHP3029")]
    public void Invalid_accesses_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Readonly_source_cannot_call_writable_receiver()
    {
        var compilation = FrontendTests.Compile(Source("return 0;", "static void Bad(in Leaf? value){value?.Put(7);}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3006");
    }

    [Fact]
    public void Sharpest_class_extension_can_borrow_the_conditional_receiver()
    {
        var source = Source("Leaf? x=new Leaf{Value=7};return x?.Borrowed()??0;")
            .Replace("static class Extensions{", "static class Extensions{public static int Borrowed(this in Leaf value)=>value.Value;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
    }

    public static IEnumerable<object[]> SharpestValues()
    {
        yield return ["string", "string? x=$\"{7}\";return x?.ByteLength??0;", "", 1, 1];
        yield return ["string_chain", "string? x=$\"{7}\";return x?.AsBytes()[0]??0;", "", 55, 1];
        yield return ["owning_struct", "Packet? x=new Packet{Item=new Leaf{Value=3}};int y=x?.Add(4)??0;return y+((Packet)x).Item.Value;", "struct Packet{public Leaf Item;public int Add(int n){Item.Value+=n;return Item.Value;}}", 14, 1];
        yield return ["replace_payload", "Leaf? x=new Leaf();x?.Replace(7);return x?.Value??0;", "static class More{public static void Replace(this ref Leaf value,int n){value=new Leaf{Value=n};}}", 7, 2];
    }

    private static string SharpestSource(string body, string extra) => Source(body).Replace("class Leaf", extra + "class Leaf");

    [Theory]
    [MemberData(nameof(SharpestValues))]
    public void Native_ownership_contracts_are_preserved(string name, string body, string extra, int expected, int allocations)
    {
        _ = name;
        var compilation = FrontendTests.Compile(SharpestSource(body, extra));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Fact]
    public void Imported_generic_extensions_keep_the_open_body_binding()
    {
        const string source = """
            using Extra;
            namespace Extra { static class Extension { public static int Code<T>(this T value,int code=7)=>code; } }
            struct Counter { public int Code()=>99; }
            static class Program {
                static int Read<T>(T? value) where T:unmanaged=>value?.Code(code:7)??0;
                static int Main()=>Read<Counter>(new Counter());
            }
            """;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "missing_void" or "mutate" or "copy_snapshot" or "chain" or "extract_owner")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }

    public static IEnumerable<object[]> NativeOwners() => SharpestValues()
        .Where(c => (string)c[0] is "owning_struct" or "replace_payload")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(NativeOwners))]
    public async Task Native_owner_updates_match_reference(string name, string body, string extra, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(SharpestSource(body, extra));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
