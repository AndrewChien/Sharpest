using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConstructorConversionTests
{
    private static string Source(string types,string body,string methods="") => "using System;class Leaf{public int Value;}"+
        types+"static class Program{static int Mark(ref int trace,int n){trace=trace*10+n;return n;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name,string types,string body,int allocations=0,string methods="") => [name,Source(types,body,methods),allocations];

    public static IEnumerable<object[]> Values()
    {
        const string scalar="struct S{public int Value;public S(int n){Value=7;}public S(bool n){Value=3;}}";
        yield return Case("int_bool",scalar,"S a=new(2);return a.Value;");
        yield return Case("bool_int",scalar,"S a=new(true);return a.Value+4;");
        yield return Case("source_order", "struct S{public int Value;public S(int a,int b){Value=a*10+b;}public S(bool a,bool b){Value=0;}}",
            "int trace=0;S a=new(b:Mark(ref trace,1),a:Mark(ref trace,2));return trace==12&&a.Value==21?7:0;");
        yield return Case("int_identity", "struct S{public int Value;public S(byte n){Value=3;}public S(int n){Value=7;}}", "S a=new(7);return a.Value;");
        yield return Case("byte_identity", "struct S{public int Value;public S(byte n){Value=7;}public S(int n){Value=3;}}", "byte n=7;S a=new(n);return a.Value;");
        yield return Case("char_identity", "struct S{public int Value;public S(char n){Value=7;}public S(int n){Value=3;}}", "S a=new('x');return a.Value;");
        yield return Case("constant_byte", "struct S{public int Value;public S(byte n){Value=n;}public S(bool n){Value=0;}}", "const int n=7;S a=new(n);return a.Value;");
        yield return Case("enum_zero", "enum E{Zero}struct S{public int Value;public S(E n){Value=7;}public S(bool n){Value=0;}}", "S a=new(0);return a.Value;");
        yield return Case("nullable_payload", "struct S{public int Value;public S(int? n){Value=n.Value;}public S(bool n){Value=0;}}", "S a=new(7);return a.Value;");
        yield return Case("nullable_identity", "struct S{public int Value;public S(int n){Value=3;}public S(int? n){Value=n.Value;}}", "int? n=7;S a=new(n);return a.Value;");
        yield return Case("scalar_before_nullable", "struct S{public int Value;public S(int n){Value=7;}public S(int? n){Value=3;}}", "S a=new(1);return a.Value;");
        yield return Case("null_target", "struct S{public int Value;public S(int? n){Value=n.HasValue?0:7;}public S(bool n){Value=0;}}", "S a=new(null);return a.Value;");
        yield return Case("null_better_target", "struct S{public int Value;public S(byte? n){Value=7;}public S(int? n){Value=3;}}", "S a=new(null);return a.Value;");
        yield return Case("default_better_target", "struct S{public int Value;public S(byte n){Value=7;}public S(int n){Value=3;}}", "S a=new(default);return a.Value;");
        yield return Case("optional_tie", "struct S{public int Value;public S(int n){Value=7;}public S(int n,int extra=0){Value=3;}}", "S a=new(1);return a.Value;");
        yield return Case("conversion_before_defaults", "struct S{public int Value;public S(byte n){Value=3;}public S(int n,int extra=0){Value=7;}}", "S a=new(1);return a.Value;");
        yield return Case("value_before_in", "struct S{public int Value;public S(int n){Value=7;}public S(in int n){Value=3;}}", "int n=1;S a=new(n);return a.Value;");
        yield return Case("explicit_in", "struct S{public int Value;public S(int n){Value=3;}public S(in int n){Value=7;}}", "int n=1;S a=new(in n);return a.Value;");
        yield return Case("in_before_optional_value", "struct S{public int Value;public S(in int n){Value=7;}public S(int n,int extra=0){Value=3;}}", "int n=1;S a=new(n);return a.Value;");
        yield return Case("private_removed", "class S{public int Value;private S(int n){Value=3;}public S(byte n){Value=7;}}", "S a=new(1);return a.Value;",1);
        yield return Case("private_zero_removed", "class S{public int Value;private S(){Value=3;}public S(int n=7){Value=n;}}", "S a=new();return a.Value;",1);
        yield return Case("array_identity", "struct S{public int Value;public S(int[] n){Value=n[0];}public S(ReadOnlySpan<int> n){Value=0;}}", "int[] n={7};S a=new(n);return a.Value;",1);
        yield return Case("mutable_view", "readonly ref struct S{public ReadOnlySpan<int> Data{get;}public S(Span<int> n){Data=n;}public S(ReadOnlySpan<int> n){Data=n;}}", "int[] n={7};Span<int> view=n;S a=new(view);return a.Data[0];",1);
        yield return Case("readonly_view", "readonly ref struct S{public ReadOnlySpan<int> Data{get;}public S(Span<int> n){Data=n;}public S(ReadOnlySpan<int> n){Data=n;}}", "int[] n={7};ReadOnlySpan<int> view=n;S a=new(view);return a.Data[0];",1);
        yield return Case("typed_out", "struct S{public S(out int n){n=7;}public S(out bool n){n=false;}}", "S a=new(out int n);return n;");
        yield return Case("out_context_from_later", "struct S{public int Value;public S(out int n,int tag){n=3;Value=tag;}public S(out bool n,bool tag){n=false;Value=0;}}", "S a=new(out var n,4);return a.Value+n;");
        yield return Case("existing_out_position", "struct S{public S(out int n,int tag){n=tag;}public S(out bool n,int tag){n=false;}}", "int n;S a=new(out n,7);return n;");
        yield return Case("common_out_local", "struct S{public int Value;public S(out int n,int tag){n=3;Value=tag;}public S(out int n,bool tag){n=0;Value=0;}}", "S a=new(out var n,4);return n+a.Value;");
        yield return Case("deferred_new", "struct S{public Leaf Item;public S(Leaf n,int tag){Item=n;}public S(int n,bool tag){Item=new(){Value=0};}}", "S a=new(new(){Value=7},3);return a.Item.Value;",1);
        yield return Case("deferred_lambda", "struct S{public int Value;public S(Func<int,int> map,int n){Value=map(n);}public S(int map,bool n){Value=0;}}", "S a=new(static n=>n+3,4);return a.Value;");
        yield return Case("lambda_arity", "struct S{public int Value;public S(Func<int> map){Value=map();}public S(Func<int,int> map){Value=0;}}", "S a=new(static ()=>7);return a.Value;");
        yield return Case("generic_selection_preserved", "struct S<T>{public int Value;public S(T input){Value=3;}public S(int input){Value=7;}}", "S<int> a=new(1);S<int> b=Make(1);return a.Value==7&&b.Value==3?7:0;",methods:"static S<T> Make<T>(T input)=>new(input);");
        yield return Case("generic_nested_specificity", "struct S<T>{public int Value;public S(T[] input){Value=3;}public S(int[] input){Value=7;}}", "int[] n={1};S<int> a=new(n);return a.Value;",1);
        yield return Case("generic_class_forward", "class S<T>{public int Value;public S(T input){Value=3;}public S(int input){Value=7;}}", "S<int> a=Make(1);return a.Value==3?7:0;",1,methods:"static S<T> Make<T>(T input)=>new(input);");
        yield return Case("array_view_better_target", "readonly ref struct S{public ReadOnlySpan<int> Data{get;}public int Tag{get;}public S(Span<int> n){Data=n;Tag=7;}public S(ReadOnlySpan<int> n){Data=n;Tag=3;}}", "int[] n={1};S a=new(n);return a.Tag;",1);
        yield return Case("shared_tuple_context", "struct S{public int Value;public S((byte n,int b) input,int tag){Value=input.n;}public S((byte n,int b) input,bool tag){Value=0;}}", "S a=new((7,0),1);return a.Value;");
        yield return Case("typed_tuple_input", "struct S{public int Value;public S((byte n,int b) input){Value=7;}public S((int n,int b) input){Value=3;}}", "(byte n,int b) input=((byte)1,0);S a=new(input);return a.Value;");
        yield return Case("deferred_output_source_order", "struct S{public int Value;public S(out int n,int tag,bool take){n=3;Value=tag;}public S(out bool n,bool tag,int take){n=false;Value=0;}}", "int trace=0;S a=new(out var n,Mark(ref trace,4),true);return trace==4?a.Value+n:0;");
        yield return Case("deferred_method_group", "struct S{public int Value;public S(Func<int,int> map,int n){Value=map(n);}public S(int map,bool n){Value=0;}}", "S a=new(Seven,4);return a.Value;",methods:"static int Seven(int n)=>n+3;");
        yield return Case("byte_to_nullable_target", "struct S{public int Value;public S(byte n){Value=7;}public S(int? n){Value=3;}}", "S a=new(1);return a.Value;");
        yield return Case("two_argument_dominance", "struct S{public int Value;public S(int a,int b){Value=7;}public S(byte a,int b){Value=3;}public S(int a,byte b){Value=4;}}", "S a=new(1,1);return a.Value;");
        yield return Case("owned_choice", "struct S{public Leaf Item;public S(Leaf input){Item=input;}public S(int input){Item=new(){Value=input};}}", "Leaf n=new(){Value=7};S a=new(n);return a.Item.Value;",1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Constructor_conversions_match_csharp_and_resources(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row=>(string)row[0] is "source_order" or "nullable_payload" or "common_out_local" or "generic_selection_preserved" or "owned_choice")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_overload_conversions_execute(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("struct S{public S(byte n){}public S(bool n){}}","S a=new(256);return 0;","SHP1004")]
    [InlineData("struct S{public S(ref int n){}public S(ref bool n){}}","byte n=1;S a=new(ref n);return 0;","SHP1004")]
    [InlineData("struct S{public S(int? n){}public S(bool? n){}}","S a=new(null);return 0;","SHP3060")]
    [InlineData("struct S{public S(int a,byte b){}public S(byte a,int b){}}","S a=new(1,1);return 0;","SHP3060")]
    [InlineData("struct S{public S(int n,int a=0){}public S(int n,bool b=false){}}","S a=new(1);return 0;","SHP3060")]
    [InlineData("struct S{public S(out int n){n=0;}public S(out bool n){n=false;}}","S a=new(out var n);return 0;","SHP3060")]
    [InlineData("struct S{public S(Func<int,int> n){}public S(Func<bool,bool> n){}}","S a=new(static n=>n);return 0;","SHP3060")]
    [InlineData("struct S{public S(int[] n){}public S(ReadOnlySpan<int> n){}}","int[] n={7};S a=new(n);return n[0];","OWN2001")]
    [InlineData("readonly ref struct S{public ReadOnlySpan<int> Data{get;}public S(ReadOnlySpan<int> n){Data=n;}public S(int n,ReadOnlySpan<int> anchor){Data=anchor;}}","int[] n={7};S a=new(n);n[0]=9;return a.Data[0];","OWN2002")]
    [InlineData("struct S{public S(out int n,int tag){n=tag;}public S(out int n,bool tag){n=0;}}","S a=new(out var n,n);return 0;","SHP2001")]
    [InlineData("struct Pair<A,B>{}struct S<T>{public S(Pair<T,int> a,int b){}public S(Pair<int,T> a,T b){}}","Pair<int,int> a=default;S<int> s=new(a,1);return 0;","SHP3060")]
    [InlineData("class S<T> where T:unmanaged{public S(T input=default){}public S(int input=0){}}","S<int> a=new();return 0;","SHP3060")]
    [InlineData("struct S{public S(out int n,int tag){n=3;}public S(out int n,bool tag){n=0;}}","S a=new(out int n,n=4);return n;","OWN2002")]
    [InlineData("struct S<T> where T:unmanaged{public S(T input,int extra=0){}public S(int input,bool extra=false,int third=0){}}","S<int> a=new(1);return 0;","SHP3060")]
    public void Ambiguities_invalid_conversions_and_lifetimes_are_rejected(string types,string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(types,body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("mode_and_specificity","struct S<T> where T:unmanaged{public int Value;public S(T input){Value=7;}public S(in int input){Value=3;}}","S<int> a=new(1);return a.Value;")]
    [InlineData("defaults_and_specificity","struct S<T> where T:unmanaged{public int Value;public S(T input){Value=7;}public S(int input,int tag=0){Value=3;}}","S<int> a=new(1);return a.Value;")]
    [InlineData("output_and_specificity","struct S<T> where T:unmanaged{public int Value;public S(out T input){Value=7;input=default;}public S(out int input){Value=3;input=0;}}","S<int> a=new(out int n);return a.Value;")]
    public void Composite_tie_breakers_match_csharp(string name,string types,string body)
    {
        _=name;
        var source=Source(types,body);
        var expected=CSharpDifferentialTests.ExecuteCSharp(source);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,compilation.Interpret());
        compilation.EmitLlvm();
    }
}
