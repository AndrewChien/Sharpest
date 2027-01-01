using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StaticInterfaceSetterTests
{
    private const string Contract = "interface I{static abstract int Value{set;}}";
    private const string Sink = Contract+"struct C:I{public static int Value{set{if(value!=7)_=Program.Crash();value=99;}}}";
    private const string Writer = "static int Write<C>()where C:I=>C.Value=7;";
    private static string Source(string types, string methods, string body, string imports = "") =>
        "using System;"+imports+"class Leaf{public int Number;}"+types+"static class Program{public static int Crash(){int zero=0;return 1/zero;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string types, string methods, string body, int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("set_only_snapshot", Sink, Writer, "return Write<C>();");
        yield return Case("setter_before_getter", "interface I{static abstract int Value{set;get;}}struct C:I{public static int Value{get=>3;set{if(value!=7)_=Program.Crash();value=99;}}}", "static int Write<C>()where C:I=>C.Value+=4;", "return Write<C>();");
        yield return Case("prefix", "interface I{static abstract int Value{get;set;}}struct C:I{public static int Value{get=>6;set{if(value!=7)_=Program.Crash();}}}", "static int Write<C>()where C:I=>++C.Value;", "return Write<C>();");
        yield return Case("postfix", "interface I{static abstract int Value{get;set;}}struct C:I{public static int Value{get=>7;set{if(value!=8)_=Program.Crash();}}}", "static int Write<C>()where C:I=>C.Value++;", "return Write<C>();");
        yield return Case("class_implementation", Contract+"class C:I{public static int Value{set{value=99;}}}", Writer, "return Write<C>();");
        yield return Case("owned_value", "interface I{static abstract Leaf Value{set;}}struct C:I{public static Leaf Value{set{if(value.Number!=7)_=Program.Crash();}}}", "static void Write<C>(Leaf value)where C:I{C.Value=value;}", "Write<C>(new Leaf{Number=7});return 7;", 1);
        yield return Case("generic_value", "interface I<V>{static abstract V Value{set;}}struct C<V>:I<V>{public static V Value{set{}}}", "static void Write<C,V>(V value)where C:I<V>{C.Value=value;}", "Write<C<Leaf>,Leaf>(new Leaf{Number=7});return 7;", 1);
        yield return Case("generic_owner", Sink+"struct Holder<C>where C:I{public int Write<V>(V ignored)=>C.Value=7;}", "", "Holder<C> holder=new();return holder.Write(false);");
        yield return Case("local_function", Sink, "static int Write<C>()where C:I{static int Local()=>C.Value=7;return Local();}", "return Write<C>();");
        yield return Case("inherited_diamond", Sink.Replace("struct C:I", "interface A:I{}interface B:I{}interface J:A,B{}struct C:J"), "static int Write<C>()where C:J=>C.Value=7;", "return Write<C>();");
        yield return Case("derived_hiding", Sink.Replace("struct C:I", "interface J:I{new static abstract int Value{set;}}struct C:J"), "static int Write<C>()where C:J=>C.Value=7;", "return Write<C>();");
        yield return Case("type_name_shadow", "class T{public static int Value{set=>_=Program.Crash();}}"+Sink, "static int Write<T>()where T:I=>T.Value=7;", "return Write<C>();");
        yield return Case("nullable_missing", "interface I{static abstract int? Value{get;set;}}struct C:I{public static int? Value{get=>null;set{if(value!=7)_=Program.Crash();value=null;}}}", "static int Write<C>()where C:I=>C.Value??=7;", "return Write<C>();");
        yield return Case("nullable_present", "interface I{static abstract int? Value{get;set;}}struct C:I{public static int? Value{get=>7;set=>_=Program.Crash();}}", "static int Write<C>()where C:I=>C.Value??=Program.Crash();", "return Write<C>();");
        yield return Case("owned_nullable_missing", "interface I{static abstract Leaf? Value{get;set;}}struct C:I{public static Leaf? Value{get=>null;set{if(((Leaf)value).Number!=7)_=Program.Crash();}}}", "static void Write<C>()where C:I{C.Value??=new Leaf{Number=7};}", "Write<C>();return 7;", 1);
        yield return Case("owned_nullable_present", "interface I{static abstract Leaf? Value{get;set;}}struct C:I{public static Leaf? Value{get=>new Leaf{Number=7};set=>_=Program.Crash();}}", "static void Write<C>()where C:I{C.Value??=Make();}static Leaf Make(){_=Program.Crash();return new Leaf();}", "Write<C>();return 7;", 1);
        yield return Case("byte_conversion", "interface I{static abstract byte Value{set;}}struct C:I{public static byte Value{set{value=0;}}}", "static byte Write<C>()where C:I=>C.Value=7;", "return Write<C>();");
        yield return Case("delegate_property", "interface I{static abstract Func<int,int> Value{get;set;}}struct C:I{public static Func<int,int> Value{get=>static input=>input;set{if(value(7)!=7)_=Program.Crash();value=static input=>0;}}}", "static int Write<C>()where C:I{Func<int,int> saved=C.Value=static input=>input;return saved(7)+C.Value(7)-7;}", "return Write<C>();");
        yield return Case("get_only_contract_read", "interface I{static abstract int Value{get;}}struct C:I{public static int Value{get=>7;set=>_=Program.Crash();}}", "static int Read<C>()where C:I=>C.Value;", "return Read<C>();");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Static_writes_match_csharp_and_release_resources(string name, string source, int allocations)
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
    [InlineData("interface I{static abstract int Value{set;}}struct C:I{public int Value{set{}}}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{set;}}struct C:I{public static int Value=>7;}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{set;}}struct C:I{public static int Value{get=>7;private set{}}}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{set;}}struct C:I{public static int Value{get=>7;internal set{}}}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{set;}}struct C:I{public static bool Value{set{}}}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{set;}}struct C:I{public static int Value(int value)=>value;}", "SHP3041")]
    [InlineData("interface I{static abstract int Value{get;set;}}struct C:I{public static int Value{set{}}}", "SHP3041")]
    [InlineData("interface I{static int Value{set;}}", "SHP3040")]
    [InlineData("interface I{static abstract int Value{set{}}}", "SHP0002")]
    [InlineData("interface I{static abstract int Value{get;private set;}}", "SHP0002")]
    [InlineData("interface I{static abstract int Value{get;init;}}", "SHP0002")]
    [InlineData("interface I{static abstract ref int Value{get;set;}}", "SHP0002")]
    [InlineData("interface I{static abstract ReadOnlySpan<int> Value{set;}}", "SHP3013")]
    [InlineData("interface I{static abstract int this[int key]{set;}}", "SHP0002")]
    public void Unused_declarations_and_implementations_require_a_public_static_setter(string types, string code)
        => Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData(Sink, "", "I.Value=7;return 0;", "SHP3040")]
    [InlineData(Sink, "static int Bad<C>()=>C.Value=7;", "return 0;", "SHP3038")]
    [InlineData("class T{public static int Value{set{}}}", "static int Bad<T>()=>T.Value=7;", "return 0;", "SHP3038")]
    [InlineData(Contract, "static int Bad<C>()where C:I=>C.Value;", "return 0;", "SHP3038")]
    [InlineData(Contract, "static int Bad<C>()where C:I=>C.Value+=7;", "return 0;", "SHP3003")]
    [InlineData(Contract, "static void Bad<C>()where C:I{C.Value(7);}", "return 0;", "SHP3038")]
    [InlineData(Contract, "static Action<int> Bad<C>()where C:I=>C.Value;", "return 0;", "SHP3038")]
    [InlineData("interface I{static abstract int Value{get;}}struct C:I{public static int Value{get=>0;set{}}}", Writer, "return Write<C>();", "SHP3004")]
    [InlineData("interface I{int Value{set;}}", Writer, "return 0;", "SHP3038")]
    [InlineData(Contract+"interface J{static abstract int Value{set;}}", "static int Bad<C>()where C:I,J=>C.Value=7;", "return 0;", "SHP3042")]
    [InlineData(Contract+"interface J:I{new static abstract int Value{get;}}", "static int Bad<C>()where C:J=>C.Value=7;", "return 0;", "SHP3004")]
    [InlineData("interface I{static abstract Leaf Value{set;}}", "static void Bad<C>(Leaf value)where C:I{C.Value=value;C.Value=value;}", "return 0;", "OWN2001")]
    [InlineData("interface I{static abstract Leaf Value{set;}}", "static Leaf Bad<C>(Leaf value)where C:I=>C.Value=value;", "return 0;", "SHP3014")]
    [InlineData("interface I{static abstract Leaf? Value{get;set;}}", "static Leaf Bad<C>()where C:I=>C.Value??=new Leaf();", "return 0;", "SHP3014")]
    public void Open_writes_keep_accessors_static_dispatch_and_ownership_boundaries(string types, string methods, string body, string code)
        => Reject(Source(types, methods, body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Imported_interface_setter_cannot_be_called_directly()
        => Reject(Source(Sink, "", "Value=7;return 0;", "using static I;"), "SHP3040");

    [Fact]
    public void Direct_and_constraint_updates_share_the_actual_accessors()
    {
        var source = Source("interface I{static abstract int Value{get;set;}}struct C:I{public static int Value{get=>3;set{value=99;}}}",
            "static int Add<C>()where C:I=>C.Value+=4;", "return Add<C>()+ (C.Value+=4)-7;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var setter = Assert.Single(compilation.Hir!.Functions, body => body.Symbol.Container == "C" && body.Symbol.SourceName == "<set_Value>").Symbol;
        var getter = Assert.Single(compilation.Hir.Functions, body => body.Symbol.Container == "C" && body.Symbol.SourceName == "<get_Value>").Symbol;
        var factory = Assert.Single(compilation.Hir.Functions, body => body.Symbol.Name.StartsWith("Add<", StringComparison.Ordinal));
        var update = Assert.IsType<HirPropertyUpdate>(Assert.IsType<HirReturn>(Assert.Single(factory.Body.Statements)).Value);
        Assert.Same(setter, update.Setter.Function);
        Assert.Same(getter, Assert.IsType<HirCall>(update.Previous.Initializer).Function);
        Assert.Null(setter.Receiver);
        Assert.Single(setter.Parameters);
        compilation.EmitLlvm();
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_static_setter_calls_preserve_results_and_failure(bool panic)
    {
        var source = Source(Contract+"struct C:I{public static int Value{set{"+(panic?"_=Program.Crash();":"if(value!=7)_=Program.Crash();value=99;")+"}}}struct Holder<C>where C:I{public int Write<V>(V ignored)=>C.Value=7;}", "", "Holder<C> holder=new();return holder.Write(false);");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "static-interface-setter.exe"), optimize: true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
