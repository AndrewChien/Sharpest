using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PropertyInitializerTests
{
    private const string Counter = "struct C{public int Stored;public int Value{get=>Stored;set=>Stored=value;}}";
    private static string Source(string types, string body, string methods = "", string imports = "") =>
        "using System;"+imports+"class Leaf{public int Value;}"+types+"static class Program{"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string body, int allocations = 0, string methods = "", string imports = "") =>
        [name, Source(types, body, methods, imports), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("struct", Counter, "C c=new(){Value=7};return c.Value;");
        yield return Case("class", "class C{public int Stored;public int Value{set=>Stored=value;}}", "C c=new(){Value=7};return c.Stored;", 1);
        yield return Case("set_only", "struct C{public int Stored;public int Value{set{Stored=value;value=99;}}}", "C c=new(){Value=7};return c.Stored;");
        yield return Case("expression_result", Counter, "return new C{Value=7}.Stored;");
        yield return Case("discarded_creation", "class C{public int Value{set{}}}", "new C{Value=7};return 7;", 1);
        yield return Case("shadowed_name", Counter, "int Value=7;C c=new(){Value=Value};return c.Stored;");
        yield return Case("field_then_setter", "struct C{public int Stored;public int Value{set=>Stored+=value;}}", "C c=new(){Stored=3,Value=4};return c.Stored;");
        yield return Case("setter_then_field", "struct C{public int Stored;public int Extra;public int Value{set=>Stored=value;}}", "C c=new(){Value=3,Extra=4};return c.Stored+c.Extra;");
        yield return Case("automatic_properties", "struct C{public int Stored;public int Extra{get;init;}public int Other{get;set;}public int Value{set=>Stored=value;}}", "C c=new(){Value=2,Extra=3,Other=2};return c.Stored+c.Extra+c.Other;");
        yield return Case("rhs_order", "struct C{public int Stored;public int Extra;public int Value{set=>Stored=Stored*10+value;}public int Next{set=>Stored=Stored*10+value;}}", "int trace=0;C c=new(){Extra=Mark(ref trace,1),Value=Mark(ref trace,2),Next=Mark(ref trace,3)};return trace==123&&c.Stored==23?7:0;");
        yield return Case("constructor_order", "class C{public int Trace=2;public int Extra;public C(int n){Trace=Trace*10+n;}public int Value{set=>Trace=Trace*10+value;}}", "int trace=0;C c=new(Mark(ref trace,1)){Value=Mark(ref trace,3),Extra=Mark(ref trace,4)};return trace==134&&c.Trace==213&&c.Extra==4?7:0;", 1);
        yield return Case("constructor_chain", "class C{public int Stored;public C():this(3){}public C(int n){Stored=n;}public int Value{set=>Stored+=value;}}", "C c=new(){Value=4};return c.Stored;", 1);
        yield return Case("generic", "struct C<T>where T:unmanaged{public T Stored;public T Value{set=>Stored=value;}}", "C<int> c=new(){Value=7};return c.Stored;");
        yield return Case("generic_body", "struct C<T>where T:unmanaged{public T Stored;public T Value{set=>Stored=value;}}", "return Make(7).Stored;", methods: "static C<T> Make<T>(T value)where T:unmanaged=>new(){Value=value};");
        yield return Case("private_factory", "class C{public int Stored;public int Value{get=>Stored;private set=>Stored=value;}public static C Make()=>new(){Value=7};}", "C c=C.Make();return c.Stored;", 1);
        yield return Case("generic_private", "struct C<T>{public int Stored;int Value{set=>Stored=value;}public C<int> Make()=>new(){Value=7};}", "C<bool> maker=new();return maker.Make().Stored;");
        yield return Case("alias", Counter, "Box c=new(){Value=7};return c.Stored;", imports: "using Box=C;");
        yield return Case("owned_prefix", "class C{public Leaf Stored;public Leaf Value{set=>Stored=value;}}", "C c=new(){Stored=new Leaf{Value=1},Value=new Leaf{Value=7}};return c.Stored.Value;", 3);
        yield return Case("owned_struct", "struct C{public Leaf Stored;public Leaf Value{set=>Stored=value;}}", "C c=new(){Stored=new Leaf{Value=1},Value=new Leaf{Value=7}};return c.Stored.Value;", 2);
        yield return Case("owned_constructor", "class C{public Leaf Stored;public C(){Stored=new Leaf{Value=1};}public Leaf Value{set=>Stored=value;}}", "C c=new(){Value=new Leaf{Value=7}};return c.Stored.Value;", 3);
        yield return Case("owned_declaration", "class C{public Leaf Stored=new Leaf{Value=1};public Leaf Value{set=>Stored=value;}}", "C c=new(){Value=new Leaf{Value=7}};return c.Stored.Value;", 3);
        yield return Case("owned_move", "struct C{public Leaf Stored;public Leaf Value{set=>Stored=value;}}", "Leaf next=new(){Value=7};C c=new(){Stored=new Leaf{Value=1},Value=next};return c.Stored.Value;", 2);
        yield return Case("owned_drop", "struct C{public Leaf Value{set{_=value;}}}", "C c=new(){Value=new Leaf{Value=1}};return 7;", 1);
        yield return Case("generic_owned", "struct C<T>{public T Stored;public T Value{set=>Stored=value;}}", "C<Leaf> c=new(){Stored=new Leaf{Value=1},Value=new Leaf{Value=7}};return c.Stored.Value;", 2);
        yield return Case("owned_field_after_setter", "class C{public Leaf Stored=new();public Leaf Other=new();public int Flag{set{}}}", "C c=new(){Flag=1,Other=new Leaf{Value=7}};return c.Other.Value;", 4);
        yield return Case("owned_auto_after_setter", "class C{public Leaf Item{get;init;}=new();public int Flag{set{}}}", "C c=new(){Flag=1,Item=new Leaf{Value=7}};return c.Item.Value;", 3);
        yield return Case("nested", "class Outer{public C Item;}"+Counter, "Outer c=new(){Item=new C{Value=7}};return c.Item.Stored;", 1);
        yield return Case("indexer", "struct C{public int Stored;public int this[int index]{set=>Stored=Stored*10+index+value;}}", "C c=new(){[0]=3,[0]=4};return c.Stored==34?7:0;");
        yield return Case("indexer_order", "struct C{public int Stored;public int this[int index]{set=>Stored=index+value;}}", "int trace=0;C c=new(){[Mark(ref trace,3)]=Mark(ref trace,4)};return trace==34?c.Stored:0;");
        yield return Case("owned_indexer", "struct C{public Leaf Stored;public Leaf this[int index]{set=>Stored=value;}}", "C c=new(){Stored=new Leaf{Value=1},[0]=new Leaf{Value=7}};return c.Stored.Value;", 2);
        yield return Case("nullable_target", Counter, "C? c=new C{Value=7};return c.Value.Stored;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Initialization_matches_csharp_order_moves_and_cleanup(string name, string source, int allocations)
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
    [InlineData(Counter, "C c=new(){Value=1,Value=7};return 0;", "SHP1003")]
    [InlineData(Counter, "C c=new(){Value+=7};return 0;", "SHP0002")]
    [InlineData("struct C{public int Value{get=>0;private set{}}}", "C c=new(){Value=7};return 0;", "SHP1006")]
    [InlineData("struct C{public static int Value{set{}}}", "C c=new(){Value=7};return 0;", "SHP3003")]
    [InlineData("class C{public Leaf Stored;public Leaf Value{set=>Stored=value;}}", "C c=new(){Value=new Leaf(),Stored=new Leaf()};return 0;", "SHP3007")]
    [InlineData("class C{public Leaf Stored;public Leaf Value{set=>Stored=value;}}", "C c=new(){Value=new Leaf()};return 0;", "SHP3007")]
    [InlineData("class C{public Leaf Stored=new();public Leaf Value{set=>Stored=value;}}", "Leaf next=new();C c=new(){Value=next};return next.Value;", "OWN2001")]
    [InlineData("struct C{public int Stored;public int this[int index]{set=>Stored=value;}}", "C c=new(){[true]=7};return 0;", "SHP1004")]
    [InlineData("struct C{public int Stored;public int this[int index]{set=>Stored=value;}}", "C c=new(){[0,1]=7};return 0;", "SHP0002")]
    [InlineData("struct C{public int Value=>7;}", "C c=new(){Value=7};return 0;", "SHP3003")]
    [InlineData(Counter, "return Bad().Stored;", "SHP3009")]
    [InlineData("class C{public int[] Data={7};public int Flag{set{}}}", "Span<int> view=new C{Flag=1}.Data.AsSpan();return view[0];", "SHP3013")]
    public void Invalid_initializers_preserve_diagnostics(string types, string body, string code)
    {
        string methods = body.Contains("Bad()", StringComparison.Ordinal) ? "static ref C Bad()=>ref new C{Value=7};" : "";
        var compilation = FrontendTests.Compile(Source(types, body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Setter_can_drop_its_input_before_the_object_is_released()
    {
        var source = Source("class C{public Leaf Value{set{_=value;}}public int Flag{set{}}}", "C c=new(){Value=new Leaf(),Flag=7};return 7;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(new[]{"allocate:C#1","allocate:Leaf#2","drop:Leaf#2","drop:C#1"}, result.Events);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_initializers_preserve_effects_and_failure(bool panic)
    {
        var source = panic ? Source("class C{public int Value{set{int zero=value-value;_=1/zero;}}}", "C c=new(){Value=7};return 1;")
            : Source("class C{public Leaf Stored=new();public Leaf Extra{get;init;}=new();public Leaf Value{set=>Stored=value;}}"+
                "struct Index{public int Stored;public int this[int i]{set=>Stored=Stored*10+i+value;}}",
                "C c=new(){Value=new Leaf{Value=3},Extra=new Leaf{Value=4}};int trace=0;Index index=new(){[Mark(ref trace,1)]=Mark(ref trace,2),[0]=4};"+
                "return trace==12&&index.Stored==34?c.Stored.Value+c.Extra.Value:0;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "initializer.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
