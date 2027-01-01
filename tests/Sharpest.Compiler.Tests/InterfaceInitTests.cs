using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InterfaceInitTests
{
    private const string Contract = "interface I{int Value{get;init;}}";
    private const string Factory = "static T Make<T>()where T:I,new()=>new T{Value=7};";
    private const string Indexed = "interface I{int this[bool flag]{get;}int this[int row,int col]{init;}}struct C:I{public int Stored;public int this[byte a,int b]{init=>Stored=0;}public int this[int x,int y]{init=>Stored=x*10+y+value;}public int this[bool other]=>0;}";
    private static string Source(string types, string methods, string body) =>
        "class Leaf{public int Number;}"+types+"static class Program{static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+
        "static int Crash(){int zero=0;return 1/zero;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("direct_auto", Contract+"struct C:I{public int Value{get;init;}}", "", "C c=new(){Value=7};return c.Value;");
        yield return Case("class_auto", Contract+"class C:I{public int Value{get;init;}}", Factory, "C c=Make<C>();return c.Value;", 1);
        yield return Case("readonly_auto", Contract+"readonly struct C:I{public int Value{get;init;}}", "static T Make<T>()where T:unmanaged,I=>new(){Value=7};", "C c=Make<C>();return c.Value;");
        yield return Case("readonly_computed", Contract+"readonly struct C:I{public readonly int Stored;public int Value{get=>Stored;init=>Stored=value;}}", Factory, "C c=Make<C>();return c.Value;");
        yield return Case("init_only", "interface I{int Value{init;}}struct C:I{public int Stored;public int Value{init=>Stored=value;}}", Factory, "C c=Make<C>();return c.Stored;");
        yield return Case("set_factory", "interface I{int Value{set;}}struct C:I{public int Value{get;set;}}", Factory, "C c=Make<C>();return c.Value;");
        yield return Case("mixed_order", "interface I{int First{init;}int Value{init;}int Last{init;}}struct C:I{public int First{get;init;}public int Stored;public int Value{init=>Stored=First*10+value;}public int Last{get;init;}}",
            "static T Make<T>(ref int trace)where T:I,new()=>new(){First=Mark(ref trace,1),Value=Mark(ref trace,2),Last=Mark(ref trace,3)};", "int trace=0;C c=Make<C>(ref trace);return trace==123&&c.Stored==12&&c.Last==3?7:0;");
        yield return Case("owned_auto", "interface I{Leaf Value{init;}}class C:I{public Leaf Value{get;init;}}", "static T Make<T>(Leaf value)where T:I,new()=>new(){Value=value};", "C c=Make<C>(new Leaf{Number=7});return c.Value.Number;", 2);
        yield return Case("owned_overwrite", "interface I{Leaf Value{init;}}class C:I{public readonly Leaf Stored=new();public Leaf Value{init=>Stored=value;}}", "static T Make<T>(Leaf value)where T:I,new()=>new(){Value=value};", "C c=Make<C>(new Leaf{Number=7});return c.Stored.Number;", 3);
        yield return Case("generic_value", "interface I<V>{V Value{init;}}struct C<V>:I<V>{public V Value{get;init;}}", "static T Make<T,V>(V value)where T:I<V>,new()=>new(){Value=value};", "C<Leaf> c=Make<C<Leaf>,Leaf>(new Leaf{Number=7});return c.Value.Number;", 1);
        yield return Case("generic_owner", Contract+"class C:I{public int Value{get;init;}}struct Factory<T>where T:I,new(){public T Create()=>new T{Value=7};}", "", "Factory<C> f=default;C c=f.Create();return c.Value;", 1);
        yield return Case("named_overload", Indexed, "static T Make<T>(ref int trace)where T:I,new()=>new(){[col:Mark(ref trace,1),row:(byte)Mark(ref trace,2)]=Mark(ref trace,3)};", "int trace=0;C c=Make<C>(ref trace);return trace==123&&c.Stored==24?7:0;");
        yield return Case("computed_set_factory", "interface I{int Value{set;}}struct C:I{public int Stored;public int Value{set=>Stored=value;}}", Factory, "C c=Make<C>();return c.Stored;");
        yield return Case("distinct_implementations", Contract+"struct C:I{public int Value{get;init;}}struct D:I{public int Stored;public int Value{get=>Stored;init=>Stored=value;}}", Factory, "C first=Make<C>();D second=Make<D>();return first.Value+second.Value-7;");
        yield return Case("signature_collision", "interface I<K>{int this[K key]{init;}int this[int key]{init;}}struct C<K>:I<K>{public int Stored;public int this[int other]{init=>Stored=0;}public int this[K other]{init=>Stored=value;}}", "static T Make<T,K>(K key)where T:I<K>,new()=>new(){[key]=7};", "C<int> c=Make<C<int>,int>(0);return c.Stored;");
        yield return Case("inherited", Contract+"interface J:I{}struct C:J{public int Value{get;init;}}", "static T Make<T>()where T:J,new()=>new(){Value=7};", "C c=Make<C>();return c.Value;");
        yield return Case("owned_index", "interface I{int this[Leaf key]{init;}}struct C:I{public int Stored;public int this[Leaf item]{init=>Stored=item.Number+value;}}", "static T Make<T>(Leaf key)where T:I,new()=>new(){[key]=4};", "C c=Make<C>(new Leaf{Number=3});return c.Stored;", 1);
        yield return Case("real_constructor", Contract+"class C:I{public int Stored;public C(){Stored=3;}public int Value{get=>Stored;init=>Stored+=value;}}", "static T Make<T>()where T:I,new()=>new(){Value=4};", "C c=Make<C>();return c.Value;", 1);
        yield return Case("forwarded", Contract+"struct C:I{public int Value{get;init;}}", Factory+"static T Forward<T>()where T:I,new()=>Make<T>();", "C c=Forward<C>();return c.Value;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Initialization_matches_csharp_and_releases_resources(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.DoesNotContain(compilation.Hir!.Functions, function => function.Symbol.Id < 0);
        Assert.DoesNotContain(compilation.Hir.Types, type => type.IsInterface);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("interface I{int Value{init;}}struct C:I{public int Value{get;set;}}")]
    [InlineData("interface I{int Value{init;}}struct C:I{public int Value{set{}}}")]
    [InlineData("interface I{int Value{init;}}struct C:I{public int Value{get;private init;}}")]
    [InlineData("interface I{int Value{init;}}struct C:I{public int Value{get=>0;internal init{}}}")]
    [InlineData("interface I{int Value{init;}}struct C:I{public int Value;}")]
    [InlineData("interface I{int this[int key]{init;}}struct C:I{public int this[int key]{set{}}}")]
    public void Unused_implementations_require_a_public_init_accessor(string types)
    {
        var compilation = FrontendTests.Compile(Source(types, "", "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3041");
    }

    [Theory]
    [InlineData(Contract, "static void Bad<T>(ref T c)where T:I{c.Value=7;}", "return 0;", "SHP3051")]
    [InlineData(Contract, "static int Bad<T>(ref T c)where T:I=>c.Value+=7;", "return 0;", "SHP3051")]
    [InlineData("interface I{int this[int key]{init;}}", "static void Bad<T>(ref T c)where T:I{c[0]=7;}", "return 0;", "SHP3051")]
    [InlineData("interface I{int Value{get;}}", Factory, "return 0;", "SHP3003")]
    [InlineData("interface I{}struct C:I{public int Value{get;init;}}", Factory, "C c=Make<C>();return c.Value;", "SHP3003")]
    [InlineData(Contract, "static T Bad<T>()where T:I=>new(){Value=7};", "return 0;", "SHP3038")]
    [InlineData(Contract, "static T Bad<T>()where T:I,new()=>new(1){Value=7};", "return 0;", "SHP3038")]
    [InlineData(Contract, "static T Bad<T>()where T:I,new()=>new(){Value=1,Value=7};", "return 0;", "SHP1003")]
    [InlineData("interface I{Leaf First{init;}Leaf Last{init;}}", "static T Bad<T>(Leaf value)where T:I,new()=>new(){First=value,Last=value};", "return 0;", "OWN2001")]
    [InlineData("interface I{int this[byte key]{get;}int this[int key]{init;}}", "static T Bad<T>()where T:I,new()=>new(){[(byte)0]=7};", "return 0;", "SHP3003")]
    [InlineData("interface I{int Value{init;}}interface J:I{new int Value{get;}}", "static T Bad<T>()where T:J,new()=>new(){Value=7};", "return 0;", "SHP3003")]
    [InlineData("interface I{int Value{init;}}interface J{int Value{init;}}", "static T Bad<T>()where T:I,J,new()=>new(){Value=7};", "return 0;", "SHP3042")]
    [InlineData("interface I{int Value{init;}}class C:I{public Leaf Missing;public int Value{init{}}}", Factory, "C c=Make<C>();return 0;", "SHP3007")]
    [InlineData("interface I{int Value{init;}}class C:I{public Leaf Missing;public int Value{get;init;}}", Factory, "C c=Make<C>();return 0;", "SHP3007")]
    public void Open_initializers_keep_contract_phase_and_ownership_boundaries(string types, string methods, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, methods, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_initialization_preserves_binding_and_failure(bool panic)
    {
        var source = Source(Indexed, "static T Make<T>(ref int trace)where T:I,new()=>new(){[col:Mark(ref trace,1),row:(byte)Mark(ref trace,2)]="+(panic?"Crash()":"Mark(ref trace,3)")+"};",
            "int trace=0;C c=Make<C>(ref trace);return trace==123&&c.Stored==24?7:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "interface-init.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
