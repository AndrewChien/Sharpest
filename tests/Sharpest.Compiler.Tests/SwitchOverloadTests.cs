using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SwitchOverloadTests
{
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];
    private const string Numbers = "struct A{public static implicit operator int(A value)=>7;}struct B{public static implicit operator int(B value)=>0;}";
    private const string Picks = "static int Pick(int value)=>value;static int Pick(bool value)=>0;";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("ordinary", "int key=0;return Pick(key switch{0=>new A(),_=>new B()});", Picks, Numbers);
        yield return Case("reversed", "int key=1;return Pick(key switch{0=>new B(),_=>new A()});", Picks, Numbers);
        yield return Case("constant_target", "bool key=true;return Pick(key switch{true=>7,false=>0});", "static int Pick(byte value)=>value;static int Pick(bool value)=>0;");
        yield return Case("natural_identity", "bool key=true;return Pick(key switch{true=>7,false=>0});", "static int Pick(int value)=>value;static int Pick(byte value)=>0;");
        yield return Case("better_target", "int key=0;return Pick(key switch{0=>new A(),_=>new B()});", "static int Pick(int value)=>0;static int Pick(N value)=>value.Value;", "struct A{public static implicit operator N(A value)=>new(){Value=7};public static implicit operator int(A value)=>0;}struct B{public static implicit operator N(B value)=>new();public static implicit operator int(B value)=>0;}struct N{public int Value;public static implicit operator int(N value)=>value.Value;}");
        yield return Case("tuple_branch", "int key=0;return Pick(key switch{0=>(new A(),0),_=>(new B(),0)});", "static int Pick((int,int) value)=>value.Item1;static int Pick((bool,int) value)=>0;", Numbers);
        yield return Case("switch_in_tuple", "int key=0;return Pick((key switch{0=>new A(),_=>new B()},0));", "static int Pick((int,int) value)=>value.Item1;static int Pick((bool,int) value)=>0;", Numbers);
        yield return Case("constructor", "int key=0;N result=new(key switch{0=>new A(),_=>new B()});return result.Value;", "", Numbers+"struct N{public int Value;public N(int value){Value=value;}public N(bool value){Value=0;}}");
        yield return Case("instance", "int key=0;Reader reader=new();return reader.Pick(key switch{0=>new A(),_=>new B()});", "", Numbers+"struct Reader{public int Pick(int value)=>value;public int Pick(bool value)=>0;}");
        yield return Case("extension", "int key=0;return 0.Pick(key switch{0=>new A(),_=>new B()});", "", Numbers+"static class Extensions{public static int Pick(this int self,int value)=>value;public static int Pick(this int self,bool value)=>0;}");
        yield return Case("generic_explicit", "int key=0;return Pick<byte>(key switch{0=>new A(),_=>new B()});", "static int Pick<T>(int value)=>value;static int Pick<T>(bool value)=>0;", Numbers);
        yield return Case("generic_other_input", "int key=0;return Pick(key switch{0=>new A(),_=>new B()},0);", "static int Pick<T>(int value,T other)=>value;static int Pick<T>(bool value,T other)=>0;", Numbers);
        yield return Case("generic_natural", "int key=0;return Pick(key switch{0=>(byte)7,_=>1000});", "static int Pick<T>(T value)=>7;static int Pick(bool value)=>0;");
        yield return Case("generic_tuple_natural", "int key=0;return Pick((key switch{0=>(byte)7,_=>1000},0));", "static int Pick<T>((T,int) value)=>7;static int Pick((bool,int) value)=>0;");
        yield return Case("generic_frozen", "return Forward(new A(),new B(),0);", "static int Forward<T,U>(T first,U second,int key)where T:I<T>where U:I<U> =>Pick(key switch{0=>first,_=>second});"+Picks, "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct A:I<A>{public static implicit operator int(A value)=>7;public static implicit operator bool(A value)=>false;}struct B:I<B>{public static implicit operator int(B value)=>0;public static implicit operator bool(B value)=>false;}");
        yield return Case("named_order", "int trace=0;int result=Pick(last:Mark(ref trace,3),value:Key(ref trace) switch{0 when Guard(ref trace)=>Make(ref trace),_=>new B()});return trace==3124?result:0;", Picks.Replace("(int value)","(int value,int last)").Replace("(bool value)","(bool value,int last)")+"static int Mark(ref int trace,int n){trace=trace*10+n;return n;}static int Key(ref int trace){trace=trace*10+1;return 0;}static bool Guard(ref int trace){trace=trace*10+2;return true;}static A Make(ref int trace){trace=trace*10+4;return new();}", Numbers);
        yield return Case("guard_capture", "int key=0;return Pick(key switch{0 when Make(out int output)=>new A(){Value=output},_=>new B()});", Picks+"static bool Make(out int output){output=7;return true;}", "struct A{public int Value;public static implicit operator int(A value)=>value.Value;}struct B{public static implicit operator int(B value)=>0;}");
        yield return Case("deferred_arm_scope", "int key=7;return Pick(key switch{int captured=>new(captured)},0);", "static int Pick(N value,int tag)=>value.Value;static int Pick(bool value,bool tag)=>0;", "struct N{public int Value;public N(int value){Value=value;}}");
        yield return Case("lambda", "int key=0;return Pick(key switch{0=>static()=>7,_=>static()=>0});", "static int Pick(Func<int> value)=>value();static int Pick(bool value)=>0;");
        yield return Case("method_group", "int key=0;return Pick(key switch{0=>Seven,_=>Zero});", "static int Pick(Func<int> value)=>value();static int Pick(bool value)=>0;static int Seven()=>7;static int Zero()=>0;");
        yield return Case("string", "string key=\"a\";return Pick(key switch{\"a\"=>new A(),_=>new B()});", Picks, Numbers);
        yield return Case("positional", "return Pick((3,4) switch{(3,var second)=>new A(){Value=3+second},_=>new B()});", Picks, "struct A{public int Value;public static implicit operator int(A value)=>value.Value;}struct B{public static implicit operator int(B value)=>0;}");
        yield return Case("nullable", "int? key=7;return Pick(key switch{int captured=>new A(){Value=captured},null=>new B()});", Picks, "struct A{public int Value;public static implicit operator int(A value)=>value.Value;}struct B{public static implicit operator int(B value)=>0;}");
        yield return Case("owned_selected", "int key=0;return Pick(key switch{0=>new A(){Child=new Leaf(){Value=7}},_=>new B(){Child=new Leaf()}});", Picks, "struct A{public Leaf Child;public static implicit operator int(A value)=>value.Child.Value;}struct B{public Leaf Child;public static implicit operator int(B value)=>value.Child.Value;}", 1);
        yield return Case("owned_in", "int key=0;A first=new(){Child=new Leaf(){Value=7}};B second=new(){Child=new Leaf()};int result=Pick(key switch{0=>first,_=>second});return result==7?first.Child.Value:0;", Picks, "struct A{public Leaf Child;public static implicit operator int(in A value)=>value.Child.Value;}struct B{public Leaf Child;public static implicit operator int(in B value)=>value.Child.Value;}", 2);
        yield return Case("borrowed_arrays", "int key=0;int[] first=[7],second=[0];int result=Pick(key switch{0=>first,_=>second});return result==7?first[0]:0;", "static int Pick(Span<int> value)=>value[0];static int Pick(ReadOnlySpan<int> value)=>0;", allocations: 2);
        yield return Case("generic_fallback", "int key=0;return Pick(key switch{0=>new A(),_=>new B()},0);", "static T Pick<T>(T value,T fallback)=>value;static T Pick<T>(bool value,T fallback)=>fallback;", Numbers);
        yield return Case("generic_natural_frozen", "return Forward(new N(),0);", "static int Forward<T>(T input,int key)where T:I<T> =>Pick(key switch{0=>input,_=>1000});static int Pick(int value)=>value;static int Pick(N value)=>0;", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}");
        yield return Case("generic_borrowed_array", "int key=0;int[] first=[7],second=[0];int result=Pick(key switch{0=>first,_=>second},0);return result==7?first[0]:0;", "static T Pick<T>(ReadOnlySpan<T> value,T fallback)where T:unmanaged =>value[0];static T Pick<T>(bool value,T fallback)=>fallback;", allocations: 2);
        yield return Case("selector_out_once", "int result=Pick(Key(out int output) switch{0=>new A(),_=>new B()});return result==7?output:0;", Picks+"static int Key(out int output){output=7;return 0;}", Numbers);
        yield return Case("arm_out_once", "int key=0;return Pick(key switch{0=>(Make(out int output),output),_=>(new B(),0)});", "static int Pick((int,int) value)=>value.Item1+value.Item2;static int Pick((bool,int) value)=>0;static A Make(out int output){output=4;return new(){Value=3};}", "struct A{public int Value;public static implicit operator int(A value)=>value.Value;}struct B{public static implicit operator int(B value)=>0;}");
        yield return Case("variant", "Sharpest.Option<int> key=Sharpest.Option<int>.Some(7);return Pick(key switch{{IsSome:true,Value:var captured}=>new A(){Value=captured},_=>new B()});", Picks, "struct A{public int Value;public static implicit operator int(A value)=>value.Value;}struct B{public static implicit operator int(B value)=>0;}");
        yield return Case("contextual_default", "int key=0;return Pick(key switch{0=>default,_=>new A()});", Picks, Numbers);
        yield return Case("deferred_tuple_output", "int key=0;return Pick(key switch{0=>(new(Make(out int output)),output),_=>(new(0),0)},0);", "static int Pick((N,int) value,int tag)=>value.Item1.Value+value.Item2;static int Pick((bool,int) value,bool tag)=>0;static int Make(out int output){output=4;return 3;}", "struct N{public int Value;public N(int value){Value=value;}}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Candidates_match_csharp_and_preserve_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "named_order" or "owned_selected")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_candidates_preserve_order_and_cleanup(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int key=0;A first=new(){Child=new Leaf(){Value=7}};B second=new(){Child=new Leaf()};int result=Pick(key switch{0=>first,_=>second});return first.Child.Value;", Picks, "struct A{public Leaf Child;public static implicit operator int(A value)=>value.Child.Value;}struct B{public Leaf Child;public static implicit operator int(B value)=>value.Child.Value;}")]
    [InlineData("return 0;", "static ReadOnlySpan<int> Bad(ReadOnlySpan<int> input,int key){int[] local=[7];return Pick(key switch{0=>input,_=>local});}static ReadOnlySpan<int> Pick(ReadOnlySpan<int> value)=>value;static ReadOnlySpan<int> Pick(bool value)=>ReadOnlySpan<int>.Empty;", "")]
    public void Ownership_and_all_borrow_origins_are_checked(string body, string methods, string types)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal) || diagnostic.Code == "SHP3010");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int key=0;return Pick(key switch{0=>new A(),_=>new B()});", Picks, "struct A{public static explicit operator int(A value)=>7;}struct B{public static explicit operator int(B value)=>0;}")]
    [InlineData("int key=0;return Pick(key switch{0=>new A(),_=>new B()});", Picks, "struct A{public static implicit operator int(A value)=>7;public static implicit operator bool(A value)=>true;}struct B{public static implicit operator int(B value)=>0;public static implicit operator bool(B value)=>false;}")]
    [InlineData("int key=0;return Pick(key switch{0=>new A(),_=>new B()});", "static int Pick<T>(T value)=>7;", Numbers)]
    [InlineData("bool key=true;return Pick(key switch{true=>7,false=>1000});", "static int Pick(byte value)=>7;static int Pick(bool value)=>0;", "")]
    public void Invalid_candidates_and_inference_are_rejected(string body, string methods, string types)
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidSwitchOverload",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
