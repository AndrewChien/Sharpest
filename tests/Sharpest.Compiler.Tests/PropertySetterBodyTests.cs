using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PropertySetterBodyTests
{
    private static string Source(string types, string body, string methods = "", string imports = "") =>
        "using System;"+imports+"class Leaf{public int Value;}struct Bits{public int Number;}"+types+
        "static class Program{static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+
        methods+"public static int Main(){"+body+"}}";

    private const string Counter = "struct C{public int Stored;public int Value{get=>Stored;set=>Stored=value;}}";
    private const string Owner = "struct C{public Leaf Stored;public Leaf Value{set=>Stored=value;}}";

    public static IEnumerable<object[]> Values()
    {
        static object[] Case(string name, string types, string body, int allocations = 0, string methods = "", string imports = "") =>
            [name, Source(types, body, methods, imports), allocations];
        yield return Case("struct", Counter, "C c=new();c.Value=7;return c.Value;");
        yield return Case("class", "class C{public int Stored;public int Value{get{return Stored;}set{Stored=value;}}}", "C c=new();c.Value=7;return c.Value;", 1);
        yield return Case("set_only", "struct C{public int Stored;public int Value{set=>Stored=value;}}", "C c=new();c.Value=7;return c.Stored;");
        yield return Case("set_first", "struct C{int stored;public int Value{set{stored=value;}get=>stored;}}", "C c=new();c.Value=7;return c.Value;");
        yield return Case("implicit_and_local_shadow", "struct C{public int Stored;int Value{set=>Stored=value;}public int Run(){int Value=1;this.Value=Value+6;return Stored;}}", "C c=new();return c.Run();");
        yield return Case("implicit", "struct C{public int Stored;int Value{set=>Stored=value;}public void Set(){Value=7;}}", "C c=new();c.Set();return c.Stored;");
        yield return Case("setter_private", "struct C{int stored;public int Value{get=>stored;private set=>stored=value;}public void Set(){Value=7;}}", "C c=new();c.Set();return c.Value;");
        yield return Case("setter_internal", "struct C{public int Stored;public int Value{get=>Stored;internal set=>Stored=value;}}", "C c=new();c.Value=7;return c.Value;");
        yield return Case("getter_not_called", "struct C{public int Stored;public int Value{get=>1/Stored;set=>Stored=value;}}", "C c=new();c.Value=7;return c.Stored;");
        yield return Case("copy_result", "struct C{public int Stored;public int Value{set{Stored=value;value=99;}}}", "C c=new();int saved=(c.Value=7);return saved==7&&c.Stored==7?7:0;");
        yield return Case("aggregate_copy_result", "struct C{public int Stored;public Bits Value{set{Stored=value.Number;value.Number=99;}}}", "C c=new();Bits saved=(c.Value=new Bits{Number=7});return saved.Number==7&&c.Stored==7?7:0;");
        yield return Case("byte_result", "struct C{public byte Value{set{value=0;}}}", "C c=new();return Select(c.Value=7);", methods: "static int Select(byte value)=>value;static int Select(int value)=>0;");
        yield return Case("receiver_once", Counter, "C[] data=new C[1];int trace=0;data[Mark(ref trace,1)-1].Value=Mark(ref trace,2);return trace==12&&data[0].Value==2?7:0;", 1);
        yield return Case("indexer_order", "struct C{public int Stored;public int this[int index]{get=>1/Stored;set=>Stored=index*10+value;}}", "C[] data=new C[1];int trace=0;data[Mark(ref trace,1)-1][Mark(ref trace,2)]=Mark(ref trace,3);return trace==123&&data[0].Stored==23?7:0;", 1);
        yield return Case("set_only_indexer", "struct C{public int Stored;public int this[int index]{set=>Stored=index+value;}}", "C c=new();c[2]=5;return c.Stored;");
        yield return Case("ref_receiver", Counter, "C c=new();Set(ref c);return c.Value;", methods: "static void Set(ref C c){c.Value=7;}");
        yield return Case("rhs_reads_receiver", Counter, "C c=new(){Stored=1};c.Value=c.Stored+6;return c.Value;");
        yield return Case("static", "static class Sink{public static int Value{set{value=99;}}}", "return Sink.Value=7;");
        yield return Case("static_import", "static class Sink{public static int Value{set{value=99;}}}", "return Value=7;", imports: "using static Sink;");
        yield return Case("static_alias", "static class Sink{public static int Value{set{value=99;}}}", "return S.Value=7;", imports: "using S=Sink;");
        yield return Case("generic_copy", "struct C<T> where T:unmanaged{public T Stored;public T Value{set=>Stored=value;}}", "C<int> c=new();int saved=(c.Value=7);return saved;");
        yield return Case("owned_store_replace", Owner, "C c=new(){Stored=new Leaf{Value=1}};c.Value=new Leaf{Value=7};return c.Stored.Value;", 2);
        yield return Case("owned_move", Owner, "C c=new(){Stored=new Leaf{Value=1}};Leaf item=new(){Value=7};_=c.Value=item;return c.Stored.Value;", 2);
        yield return Case("owned_drop", "struct C{public Leaf Value{set{_=value;}}}", "C c=new();c.Value=new Leaf{Value=1};return 7;", 1);
        yield return Case("generic_owned", "struct C<T>{public T Stored;public T Value{set=>Stored=value;}}", "C<Leaf> c=new(){Stored=new Leaf{Value=1}};c.Value=new Leaf{Value=7};return c.Stored.Value;", 2);
        yield return Case("void_arrow", Owner, "C c=new(){Stored=new Leaf{Value=1}};Set(ref c,new Leaf{Value=7});return c.Stored.Value;", 2, "static void Set(ref C c,Leaf item)=>c.Value=item;");
        yield return Case("generic_private", "struct C<T>{public int Stored;public int Value{get=>Stored;private set=>Stored=value;}public void Set(ref C<int> other){other.Value=7;}}", "C<int> c=new();C<bool> other=new();other.Set(ref c);return c.Value;");
        yield return Case("getter_interface", "interface I{int Value{get;}}struct C:I{public int Stored;public int Value{get=>Stored;set=>Stored=value;}}", "C c=new();c.Value=7;return Read(ref c);", methods: "static int Read<T>(ref T item)where T:I=>item.Value;");
        yield return Case("existing_underscore", "struct C{public int Stored;public int _{set=>Stored=value;}public int Run(){_=7;return Stored;}}", "C c=new();return c.Run();");
        yield return Case("nameof_set_only", "struct C{public int Value{set{}}}", "return nameof(C.Value) switch{\"Value\"=>7,_=>0};");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Setter_preserves_values_order_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("c.Value+=1;")]
    [InlineData("c.Value++;")]
    [InlineData("++c.Value;")]
    [InlineData("(c.Value,c.Stored)=(1,2);")]
    [InlineData("Use(ref c.Value);")]
    public void Unsupported_mutation_does_not_treat_setter_as_storage(string body)
    {
        var compilation = FrontendTests.Compile(Source(Counter, "C c=new();"+body+"return 0;", "static void Use(ref int value){}"));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct C{public int Value{set;}}")]
    [InlineData("struct C{public int Value{set{return 7;}}}")]
    [InlineData("struct C{public int this[int index]{set{Item=7;}}}")]
    [InlineData("struct C{public int Value{get=>0;init{}}}")]
    [InlineData("struct C{public readonly int Value{get=>0;set{}}}")]
    [InlineData("readonly struct C{public int Value{set{}}}")]
    [InlineData("struct C{public ref int Value{get=>ref Value;set{}}}")]
    [InlineData("interface C{int Value{get;set;}}")]
    [InlineData("struct C{public Span<int> Value{set{}}}")]
    [InlineData("struct C{public int this[int value]{set{}}}")]
    [InlineData("struct C{public int Value{set{int value=0;}}}")]
    [InlineData("struct C{public int Value{get=>0;public set{}}}")]
    [InlineData("struct C{public int Value{private set{}}}")]
    public void Invalid_setter_declarations_are_rejected_when_unused(string types)
    {
        var compilation = FrontendTests.Compile(Source(types, "return 0;"));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("struct C{public int Value{set{}}}", "C c=new();return c.Value;")]
    [InlineData("struct C{public int Value{get=>0;private set{}}}", "C c=new();c.Value=7;return 0;")]
    [InlineData("struct C{public int? Value{get=>null;set{}}}", "C c=new();c.Value??=7;return 0;")]
    [InlineData(Counter, "C c=new(){Value=7};return 0;")]
    [InlineData(Counter, "C c=new();Read(in c);return 0;")]
    [InlineData(Owner, "C c=new(){Stored=new Leaf()};Leaf item=(c.Value=new Leaf());return 0;")]
    [InlineData(Owner, "C c=new(){Stored=new Leaf()};Leaf item=new();c.Value=item;return item.Value;")]
    [InlineData(Owner, "C c=new(){Stored=new Leaf()};ref readonly Leaf alias=ref c.Stored;c.Value=new Leaf();return alias.Value;")]
    public void Writes_respect_permissions_moves_and_current_boundaries(string types, string body)
    {
        var methods = body.Contains("Read(in c)", StringComparison.Ordinal) ? "static void Read(in C c){c.Value=1;}" : "";
        var compilation = FrontendTests.Compile(Source(types, body, methods));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Right_side_cannot_invalidate_the_reserved_receiver()
    {
        var source = Source("class C{public int Value{set{}}}", "C c=new();c.Value=Replace(ref c);return 0;",
            "static int Replace(ref C c){c=new();return 7;}");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "OWN2002");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_setter_calls_and_panics(bool panic)
    {
        var source = panic
            ? Source("static class Sink{public static int Value{set{int zero=value-value;_=1/zero;}}}", "Sink.Value=7;return 1;")
            : Source(Owner+"struct Counter{public int Stored;public int this[int i]{set=>Stored=i*10+value;}}",
                "C c=new(){Stored=new Leaf{Value=1}};_=c.Value=new Leaf{Value=7};Counter[] data=new Counter[1];int trace=0;"+
                "data[Mark(ref trace,1)-1][Mark(ref trace,2)]=Mark(ref trace,3);return trace==123&&data[0].Stored==23?c.Stored.Value:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "setter.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
