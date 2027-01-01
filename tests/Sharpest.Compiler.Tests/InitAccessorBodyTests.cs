using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InitAccessorBodyTests
{
    private const string Counter = "struct C{public int Stored;public int Writes;public int Value{get=>Stored;init{Writes++;Stored=value;value=99;}}}";
    private const string Owner = "class C{public readonly Leaf Stored=new();public Leaf Value{init=>Stored=value;}}";
    private static string Source(string types, string body, string methods = "") =>
        "using System;class Leaf{public int Value;}"+types+"static class Program{"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string body, int allocations = 0, string methods = "") =>
        [name, Source(types, body, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("struct", Counter, "C c=new(){Value=7};return c.Writes==1?c.Stored:0;");
        yield return Case("class", "class C{public int Stored;public int Value{get=>Stored;init=>Stored=value;}}", "C c=new(){Value=7};return c.Value;", 1);
        yield return Case("readonly_field", "class C{public readonly int Stored;public int Value{get=>Stored;init=>Stored=value;}}", "C c=new(){Value=7};return c.Value;", 1);
        yield return Case("readonly_struct", "readonly struct C{public readonly int Stored;public int Value{get=>Stored;init=>Stored=value;}}", "C c=new(){Value=7};return c.Value;");
        yield return Case("accessor_order", "struct C{public int Stored;public int Value{init=>Stored=value;get=>Stored;}}", "C c=new(){Value=7};return c.Value;");
        yield return Case("init_only", "struct C{public int Stored;public int Value{init=>Stored=value;}}", "C c=new(){Value=7};return c.Stored;");
        yield return Case("constructor", "class C{public readonly int Stored;public int Value{get=>Stored;init=>Stored=value;}public C(int Value){(this).Value=Value;}}", "C c=new(7);return c.Value;", 1);
        yield return Case("constructor_compound", "struct C{public readonly int Stored;public int Value{get=>Stored;init=>Stored=value;}public C(){Value=1;Value+=6;}}", "C c=new();return c.Value;");
        yield return Case("constructor_increment", "struct C{public int Stored;public int Value{get=>Stored;init=>Stored=value;}public C(){(Value)=5;Value++;++Value;}}", "C c=new();return c.Value;");
        yield return Case("constructor_coalesce", "class C{readonly int? stored;public int? Value{get=>stored;init=>stored=value;}public C(){Value??=7;}}", "C c=new();return c.Value??0;", 1);
        yield return Case("constructor_snapshot", "struct C{public int Stored;public int Saved;public int Value{get=>Stored;init{Stored=value;value=99;}}public C(){Saved=(Value=7);}}", "C c=new();return c.Stored==7?c.Saved:0;");
        yield return Case("constructor_then_initializer", "class C{public readonly int Stored;public int Value{get=>Stored;init=>Stored=value;}public C(){Value=1;}}", "C c=new(){Value=7};return c.Value;", 1);
        yield return Case("chain_user_init", "struct C{public readonly int Stored;int Next{init=>Stored=value;}public int Value{get=>Stored;init=>(this).Next=value;}}", "C c=new(){Value=7};return c.Value;");
        yield return Case("chain_auto_init", "struct C{public int Stored{get;init;}public int Value{get=>Stored;init=>Stored=value;}}", "C c=new(){Value=7};return c.Value;");
        yield return Case("private_factory", "class C{public int Stored;public int Value{get=>Stored;private init=>Stored=value;}public static C Make()=>new(){Value=7};}", "C c=C.Make();return c.Value;", 1);
        yield return Case("internal_init", "struct C{public int Stored;public int Value{get=>Stored;internal init=>Stored=value;}}", "C c=new(){Value=7};return c.Value;");
        yield return Case("generic_private", "struct C<T>{public int Stored;public int Value{get=>Stored;private init=>Stored=value;}public static C<int> Make()=>new(){Value=7};}", "C<int> c=C<bool>.Make();return c.Value;");
        yield return Case("generic_copy", "struct C<T> where T:unmanaged{public T Stored;public T Value{get=>Stored;init=>Stored=value;}}", "C<int> c=new(){Stored=0,Value=7};return c.Value;");
        yield return Case("generic_body", "struct C<T> where T:unmanaged{public int Stored;public int Value{get=>Stored;init=>Stored=value;}}", "return Make(0);", methods: "static int Make<T>(T unused)where T:unmanaged{C<T> c=new(){Value=7};return c.Value;}");
        yield return Case("interface_getter", "interface I{int Value{get;}}struct C:I{public int Stored;public int Value{get=>Stored;init=>Stored=value;}}", "C c=new(){Value=7};return Read(ref c);", methods: "static int Read<T>(ref T c)where T:I=>c.Value;");
        yield return Case("index_order", "struct C{public int Stored;public int this[int i]{init=>Stored=Stored*10+i+value;}}", "int trace=0;C c=new(){[Mark(ref trace,1)]=Mark(ref trace,2),[0]=4};return trace==12&&c.Stored==34?7:0;");
        yield return Case("readonly_index", "readonly struct C{public readonly int Stored;public int this[int i]{get=>Stored;init=>Stored=value+i;}}", "C c=new(){[3]=4};return c[0];");
        yield return Case("constructor_index", "struct C{public int Stored;public int this[int i]{get=>Stored;init=>Stored=value+i;}public C(){this[3]=4;}}", "C c=new();return c.Stored;");
        yield return Case("owned_readonly_overwrite", Owner, "C c=new(){Value=new Leaf{Value=7}};return c.Stored.Value;", 3);
        yield return Case("owned_struct", "readonly struct C{public readonly Leaf Stored;public C(Leaf item){Stored=item;}public Leaf Value{init=>Stored=value;}}", "C c=new(new Leaf()){Value=new Leaf{Value=7}};return c.Stored.Value;", 2);
        yield return Case("generic_owned", "class C<T>{public readonly T Stored;public C(T item){Stored=item;}public T Value{init=>Stored=value;}}", "C<Leaf> c=new(new Leaf()){Value=new Leaf{Value=7}};return c.Stored.Value;", 3);
        yield return Case("owned_constructor", "class C{public Leaf Stored=new();public Leaf Value{init=>Stored=value;}public C(){Value=new Leaf{Value=7};}}", "C c=new();return c.Stored.Value;", 3);
        yield return Case("owned_drop", "struct C{public int Writes;public Leaf Value{init{Writes++;}}}", "C c=new(){Value=new Leaf()};return c.Writes==1?7:0;", 1);
        yield return Case("mixed_initialization", "struct C{public int Stored;public int Extra{get;init;}public int Value{init=>Stored=value;}}", "int trace=0;C c=new(){Stored=Mark(ref trace,1),Value=Mark(ref trace,2),Extra=Mark(ref trace,3)};return trace==123&&c.Stored==2&&c.Extra==3?7:0;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Init_calls_match_csharp_and_release_resources(string name, string source, int allocations)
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
    [InlineData(Counter, "C c=new();c.Value=7;return 0;", "", "SHP3051")]
    [InlineData("class C<T>{public T Value{init{}}}", "C<int> c=new();c.Value=7;return 0;", "", "SHP3051")]
    [InlineData("struct C{public int Value{init{}}public static void Bad(){Value=7;}}", "return 0;", "", "SHP1004")]
    [InlineData(Counter, "C c=new();c.Value+=7;return 0;", "", "SHP3051")]
    [InlineData(Counter, "C c=new();c.Value++;return 0;", "", "SHP3051")]
    [InlineData(Counter, "new C().Value=7;return 0;", "", "SHP3051")]
    [InlineData("class C{public int? Value{get=>null;init{}}}", "C c=new();c.Value??=7;return 0;", "", "SHP3051")]
    [InlineData("struct C{public int Value{get=>0;private init{}}}", "C c=new(){Value=7};return 0;", "", "SHP1006")]
    [InlineData("struct C{public int Value{init{}}public void Bad(){Value=7;}}", "return 0;", "", "SHP3051")]
    [InlineData("struct C{public int Value{init{}}public C(ref C other){other.Value=7;}}", "return 0;", "", "SHP3051")]
    [InlineData("struct C{public int Value{init{}}public C(){C alias=this;alias.Value=7;}}", "return 0;", "", "SHP3051")]
    [InlineData("struct C{public int Next{init{}}public int Value{init{C alias=this;alias.Next=value;}}}", "return 0;", "", "SHP3051")]
    [InlineData("struct C{public int Next{init{}}public int Value{init{void Bad(){Next=7;}Bad();}}}", "return 0;", "", "SHP3051")]
    [InlineData("struct C{public int Next{init{}}public int Value{init{Action bad=()=>Next=7;bad();}}}", "return 0;", "", "SHP3051")]
    [InlineData("class C{public int ReadOnly{get;}public int Value{init=>ReadOnly=value;}}", "return 0;", "", "SHP3004")]
    [InlineData("class C{public readonly int Stored;public int Value{init{C other=new();other.Stored=value;}}}", "return 0;", "", "SHP3006")]
    [InlineData("class C{public Leaf Stored;public Leaf Value{init=>Stored=value;}}", "C c=new(){Value=new Leaf(),Stored=new Leaf()};return 0;", "", "SHP3007")]
    [InlineData(Owner, "Leaf rhs=new();C c=new(){Value=rhs};return rhs.Value;", "", "OWN2001")]
    [InlineData("class C{public Leaf Stored=new();public Leaf Value{init=>Stored=value;}public C(){Leaf item=(Value=new Leaf());}}", "return 0;", "", "SHP3014")]
    [InlineData(Counter, "C c=new(){Value=1,Value=7};return 0;", "", "SHP1003")]
    [InlineData(Counter, "return 0;", "static void Bad(in C c){c.Value=7;}", "SHP3006")]
    [InlineData("readonly ref struct C{public readonly ReadOnlySpan<int> Data;public C(ReadOnlySpan<int> data){Data=data;}public int Value{init{Data=new int[]{7};}}}", "return 0;", "", "SHP3013")]
    public void Init_permissions_do_not_escape_to_aliases_or_regular_methods(string types, string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("class C{public static int Value{init{}}}")]
    [InlineData("class C{public int Value{get=>0;set{}init{}}}")]
    [InlineData("class C{public ref int Value{get=>ref Value;init{}}}")]
    [InlineData("interface C{int Value{get;init;}}")]
    public void Invalid_init_declarations_are_rejected_when_unused(string types)
    {
        var compilation = FrontendTests.Compile(Source(types, "return 0;"));
        Assert.False(compilation.Success);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_init_calls_preserve_ownership_order_and_failure(bool panic)
    {
        var source = panic ? Source("struct C{public int Value{init{int zero=0;_=value/zero;}}}", "C c=new(){Value=7};return 1;")
            : Source(Owner+"readonly struct I{public readonly int Stored;public int this[int index]{init=>Stored=value+index;}}",
                "int trace=0;C c=new(){Value=new Leaf{Value=7}};I indexed=new(){[Mark(ref trace,1)]=Mark(ref trace,2)};return trace==12&&indexed.Stored==3?c.Stored.Value:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "init.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
