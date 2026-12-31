using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConditionalOverloadTests
{
    private static string Source(string body, string methods, string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods, string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];
    private const string Numbers = "struct A{public static implicit operator int(A value)=>7;}struct B{public static implicit operator int(B value)=>0;}";
    private const string Picks = "static int Pick(int value)=>value;static int Pick(bool value)=>0;";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("ordinary", "bool flag=true;return Pick(flag?new A():new B());", Picks, Numbers);
        yield return Case("reversed", "bool flag=false;return Pick(flag?new B():new A());", Picks, Numbers);
        yield return Case("numeric_third_type", "bool flag=true;byte a=7;char b='x';return Pick(flag?a:b);", Picks);
        yield return Case("natural_priority", "bool flag=true;byte a=7;return Pick(flag?a:1);", "static int Pick(int value)=>value;static int Pick(byte value)=>0;");
        yield return Case("better_target", "bool flag=true;return Pick(flag?new A():new B());", "static int Pick(int value)=>0;static int Pick(N value)=>value.Value;", "struct A{public static implicit operator N(A value)=>new(){Value=7};public static implicit operator int(A value)=>0;}struct B{public static implicit operator N(B value)=>new(){Value=0};public static implicit operator int(B value)=>0;}struct N{public int Value;public static implicit operator int(N value)=>value.Value;}");
        yield return Case("tuple_branch", "bool flag=true;return Pick(flag?(new A(),0):(new B(),0));", "static int Pick((int,int) value)=>value.Item1;static int Pick((bool,int) value)=>0;", Numbers);
        yield return Case("conditional_in_tuple", "bool flag=true;return Pick((flag?new A():new B(),0));", "static int Pick((int,int) value)=>value.Item1;static int Pick((bool,int) value)=>0;", Numbers);
        yield return Case("nested", "bool first=true,second=true;return Pick(first?(second?new A():new B()):new B());", Picks, Numbers);
        yield return Case("constructor", "bool flag=true;N result=new(flag?new A():new B());return result.Value;", "", Numbers+"struct N{public int Value;public N(int value){Value=value;}public N(bool value){Value=0;}}");
        yield return Case("instance", "bool flag=true;Reader reader=new();return reader.Pick(flag?new A():new B());", "", Numbers+"struct Reader{public int Pick(int value)=>value;public int Pick(bool value)=>0;}");
        yield return Case("extension", "bool flag=true;return 0.Pick(flag?new A():new B());", "", Numbers+"static class Extensions{public static int Pick(this int self,int value)=>value;public static int Pick(this int self,bool value)=>0;}");
        yield return Case("generic_explicit", "bool flag=true;return Pick<byte>(flag?new A():new B());", "static int Pick<T>(int value)=>value;static int Pick<T>(bool value)=>0;", Numbers);
        yield return Case("generic_inferred_elsewhere", "bool flag=true;return Pick(flag?new A():new B(),0);", "static int Pick<T>(int value,T other)=>value;static int Pick<T>(bool value,T other)=>0;", Numbers);
        yield return Case("generic_natural_inference", "bool flag=true;return Pick(flag?7:0);", "static int Pick<T>(T value)=>7;static int Pick(bool value)=>0;");
        yield return Case("generic_frozen", "return Forward(new A(),new B(),true);", "static int Forward<T,U>(T first,U second,bool flag)where T:I<T>where U:I<U> =>Pick(flag?first:second);"+Picks, "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct A:I<A>{public static implicit operator int(A value)=>7;public static implicit operator bool(A value)=>false;}struct B:I<B>{public static implicit operator int(B value)=>0;public static implicit operator bool(B value)=>false;}");
        yield return Case("named_order", "int trace=0;int result=Pick(last:Mark(ref trace,3),value:Choose(ref trace)?Make(ref trace):new B());return trace==312?result:0;", "static int Pick(int value,int last)=>value;static int Pick(bool value,int last)=>0;static int Mark(ref int trace,int n){trace=trace*10+n;return n;}static bool Choose(ref int trace){trace=trace*10+1;return true;}static A Make(ref int trace){trace=trace*10+2;return new();}", Numbers);
        yield return Case("out_declaration_once", "bool flag=true;int result=Pick(flag?Make(out int output):Other(out output));return result==7?output:0;", Picks+"static A Make(out int output){output=7;return new();}static B Other(out int output){output=0;return new();}", Numbers);
        yield return Case("owned_selected", "bool flag=true;return Pick(flag?new A(){Child=new Leaf(){Value=7}}:new B(){Child=new Leaf()});", Picks, "struct A{public Leaf Child;public static implicit operator int(A value)=>value.Child.Value;}struct B{public Leaf Child;public static implicit operator int(B value)=>value.Child.Value;}", 1);
        yield return Case("contextual_default", "bool flag=false;return Pick(flag?default:new A());", Picks, Numbers);
        yield return Case("contextual_new", "bool flag=true;return Pick(flag?new(7):new(0),0);", "static int Pick(N value,int tag)=>value.Value;static int Pick(bool value,bool tag)=>0;", "struct N{public int Value;public N(int value){Value=value;}}");
        yield return Case("lambda", "bool flag=true;return Pick(flag?(static()=>7):(static()=>0));", "static int Pick(Func<int> value)=>value();static int Pick(bool value)=>0;");
        yield return Case("method_group", "bool flag=true;return Pick(flag?Seven:Zero);", "static int Pick(Func<int> value)=>value();static int Pick(bool value)=>0;static int Seven()=>7;static int Zero()=>0;");
        yield return Case("borrowed_natural_array", "bool flag=true;int[] first=[7],second=[0];int result=Pick(flag?first:second);return result==7?first[0]:0;", "static int Pick(ReadOnlySpan<int> value)=>value[0];static int Pick(bool value)=>0;", allocations: 2);
        yield return Case("better_view_target", "bool flag=true;int[] first=[7],second=[0];int result=Pick(flag?first:second);return result==7?first[0]:0;", "static int Pick(Span<int> value)=>value[0];static int Pick(ReadOnlySpan<int> value)=>0;", allocations: 2);
        yield return Case("generic_borrowed_array", "bool flag=true;int[] first=[7],second=[0];int result=Pick(flag?first:second,0);return result==7?first[0]:0;", "static T Pick<T>(ReadOnlySpan<T> value,T fallback)where T:unmanaged =>value[0];static T Pick<T>(bool value,T fallback)=>fallback;", allocations: 2);
        yield return Case("generic_natural_frozen", "return Forward(new N(),true);", "static int Forward<T>(T value,bool flag)where T:I<T> =>Pick(flag?value:0);static int Pick(int value)=>value;static int Pick(N value)=>0;", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;public static implicit operator N(int value)=>new();}");
        yield return Case("owned_skipped", "bool flag=false;return Pick(flag?new A(){Child=new Leaf()}:new B(){Child=new Leaf(){Value=7}});", Picks, "struct A{public Leaf Child;public static implicit operator int(A value)=>value.Child.Value;}struct B{public Leaf Child;public static implicit operator int(B value)=>value.Child.Value;}", 1);
        yield return Case("owned_in", "bool flag=true;A a=new(){Child=new Leaf(){Value=7}};B b=new(){Child=new Leaf()};int result=Pick(flag?a:b);return result==7?a.Child.Value:0;", Picks, "struct A{public Leaf Child;public static implicit operator int(in A value)=>value.Child.Value;}struct B{public Leaf Child;public static implicit operator int(in B value)=>value.Child.Value;}", 2);
        yield return Case("skipped_panic", "bool flag=false;return Pick(flag?Bad():new B());", Picks+"static A Bad(){int zero=0;int result=1/zero;return new();}", "struct A{public static implicit operator int(A value)=>0;}struct B{public static implicit operator int(B value)=>7;}");
        yield return Case("deferred_outputs", "bool flag=true;return Pick(flag?new(Make(out int output)):new(Other(out output)),output,0);", "static int Pick(N value,int output,int tag)=>value.Value+output;static int Pick(N value,int output,bool tag)=>0;static int Make(out int output){output=4;return 3;}static int Other(out int output){output=0;return 0;}", "struct N{public int Value;public N(int value){Value=value;}}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Candidates_match_csharp_and_preserve_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is
        "named_order" or "owned_selected" or "generic_frozen" or "generic_borrowed_array")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_candidates_preserve_evaluation_and_cleanup(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("bool flag=true;A first=new(){Child=new Leaf(){Value=7}};B second=new(){Child=new Leaf()};int result=Pick(flag?first:second);return first.Child.Value;", Picks, "struct A{public Leaf Child;public static implicit operator int(A value)=>value.Child.Value;}struct B{public Leaf Child;public static implicit operator int(B value)=>value.Child.Value;}")]
    [InlineData("return 0;", "static ReadOnlySpan<int> Bad(ReadOnlySpan<int> input,bool flag){int[] local=[7];return Pick(flag?input:local);}static ReadOnlySpan<int> Pick(ReadOnlySpan<int> value)=>value;static ReadOnlySpan<int> Pick(bool value)=>ReadOnlySpan<int>.Empty;", "")]
    public void Candidate_binding_preserves_ownership_and_borrow_origins(string body, string methods, string types)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code.StartsWith("OWN", StringComparison.Ordinal) || diagnostic.Code == "SHP3010");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("bool flag=true;return Pick(flag?7:0);", "static int Pick(byte value)=>7;static int Pick(bool value)=>0;", "")]
    [InlineData("bool flag=true;return Pick(flag?new A():new B());", Picks, "struct A{public static explicit operator int(A value)=>7;}struct B{public static explicit operator int(B value)=>0;}")]
    [InlineData("bool flag=true;return Pick(flag?new A():new B());", "static int Pick(int value)=>7;static int Pick(bool value)=>0;", "struct A{public static implicit operator int(A value)=>7;public static implicit operator bool(A value)=>true;}struct B{public static implicit operator int(B value)=>0;public static implicit operator bool(B value)=>false;}")]
    [InlineData("bool flag=true;return Pick(flag?new A():new B());", "static int Pick(byte value)=>7;static int Pick(bool value)=>0;", Numbers)]
    [InlineData("bool flag=true;return Pick(flag?new A():new B());", "static int Pick<T>(T value)=>7;", Numbers)]
    [InlineData("bool flag=true;int output;int result=Pick(flag?Make(out output):new B());return output;", Picks+"static A Make(out int output){output=7;return new();}", Numbers)]
    public void Invalid_candidates_inference_and_initialization_are_rejected(string body, string methods, string types)
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidConditionalOverload",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
