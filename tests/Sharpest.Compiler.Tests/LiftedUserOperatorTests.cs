using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class LiftedUserOperatorTests
{
    private const string Pair = "struct N{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};public static N operator -(N a)=>new(){Value=-a.Value};}";
    private const string Equality = "struct N{public int Value;public static bool operator ==(N a,N b)=>a.Value==b.Value;public static bool operator !=(N a,N b)=>a.Value!=b.Value;}";
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private static string Source(string types, string methods, string body) =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string body, string methods = "", int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("binary_present", Pair, "N? a=new N(){Value=3};N? b=new N(){Value=4};return (a+b).Value.Value;");
        yield return Case("user_boolean_null", "struct N{public static bool operator &(N a,N b)=>false;public static bool operator |(N a,N b)=>true;}", "N? a=new N();N? b=null;bool? first=a&b;bool? second=a|b;return !first.HasValue&&!second.HasValue?7:0;");
        yield return Case("tuple_null_leaf", "struct N{public static bool operator ==(N? a,N? b)=>true;public static bool operator !=(N? a,N? b)=>false;}", "N? value=new N();return (value,0)==(null,0)?7:0;");
        yield return Case("interface_tuple_in_owned", "interface I<T>where T:struct,I<T>{static abstract bool operator ==(in T a,in T b);static abstract bool operator !=(in T a,in T b);}struct N:I<N>{public Leaf Value;public static bool operator ==(in N a,in N b)=>a.Value.Value==b.Value.Value;public static bool operator !=(in N a,in N b)=>a.Value.Value!=b.Value.Value;}", "N? a=new N(){Value=new(){Value=7}};N? b=new N(){Value=new(){Value=7}};bool same=Read(in a,in b);N saved=(N)a;return same?saved.Value.Value:0;", "static bool Read<T>(in T? a,in T? b)where T:struct,I<T> =>(a,0)==(b,0);", 2);
        yield return Case("ordinary_unary_nullable", "struct N{public static int operator -(N? value)=>7;}", "N? value=null;return -value;");
        yield return Case("generic_lifted_frozen", "struct N<T>where T:struct{public static int operator +(N<T> a,T b)=>7;public static int operator +(N<T>? a,int? b)=>0;}", "N<int>? a=new N<int>();int? b=0;return Read(a,b).Value;", "static int? Read<V>(N<V>? a,V? b)where V:struct=>a+b;");
        yield return Case("in_owned_conversion", "struct A{public Leaf Value;public static implicit operator B(A value)=>new(){Value=value.Value};}struct B{public Leaf Value;}struct N{public static int operator +(N value,in B other)=>other.Value.Value;}", "N? value=new N();A? input=new A(){Value=new(){Value=7}};return (value+input).Value;", allocations: 1);
        yield return Case("interface_declared_nullable", "interface I<T>where T:struct,I<T>{static abstract int operator +(T? value,int? other);}struct N:I<N>{public static int operator +(N? value,int? other)=>7;}", "return Read<N>(null,null);", "static int Read<T>(T? value,int? other)where T:struct,I<T> =>value+other;");
        yield return Case("interface_in_owned", "interface I<T>where T:struct,I<T>{static abstract int operator +(in T a,in T b);}struct N:I<N>{public Leaf Value;public static int operator +(in N a,in N b)=>a.Value.Value+b.Value.Value;}", "N? a=new N(){Value=new(){Value=3}};N? b=new N(){Value=new(){Value=4}};int? result=Read(a,b);N saved=(N)a;return saved.Value.Value==3?result.Value:0;", "static int? Read<T>(in T? a,in T? b)where T:struct,I<T> =>a+b;", 2);
        yield return Case("interface_tuple_paths", "interface I<T>where T:struct,I<T>{static abstract bool operator ==(T a,T b);static abstract bool operator !=(T a,T b);}struct A:I<A>{public static bool operator ==(A a,A b)=>true;public static bool operator !=(A a,A b)=>false;}struct B:I<B>{public static bool operator ==(B a,B b)=>true;public static bool operator !=(B a,B b)=>false;}", "return Read<A,B>(new A(),new B());", "static int Read<T,U>(T? a,U? b)where T:unmanaged,I<T>where U:unmanaged,I<U> =>(a,b)==(a,b)?7:0;");
        yield return Case("interface_frozen_signature", "interface I<T,V>where T:struct,I<T,V>where V:struct{static abstract int operator +(T a,V b);}struct N<V>:I<N<V>,V>where V:struct{public static int operator +(N<V> a,int b)=>0;public static int operator +(N<V> a,V b)=>7;}", "return Read<N<int>,int>(new N<int>(),0).Value;", "static int? Read<T,V>(T? a,V? b)where T:struct,I<T,V>where V:struct=>a+b;");
        yield return Case("in_owned_mixed", "struct N{public Leaf Value;public static int operator +(in N a,in N b)=>a.Value.Value+b.Value.Value;}", "N? a=new N(){Value=new(){Value=3}};N b=new(){Value=new(){Value=4}};int? result=a+b;return b.Value.Value==4?result.Value:0;", allocations: 2);
        yield return Case("in_owned_unary", "struct N{public Leaf Value;public static int operator -(in N value)=>value.Value.Value;}", "N? a=new N(){Value=new(){Value=7}};int? result=-a;N saved=(N)a;return saved.Value.Value==7?result.Value:0;", allocations: 1);
        yield return Case("binary_left_null", Pair, "N? a=null;N? b=new N(){Value=4};return (a+b).HasValue?0:7;");
        yield return Case("binary_right_null", Pair, "N? a=new N(){Value=3};N? b=null;return (a+b).HasValue?0:7;");
        yield return Case("mixed_right", Pair, "N? a=new N(){Value=3};return (a+new N(){Value=4}).Value.Value;");
        yield return Case("mixed_left", Pair, "N? b=new N(){Value=4};return (new N(){Value=3}+b).Value.Value;");
        yield return Case("unary_present", Pair, "N? a=new N(){Value=-7};return (-a).Value.Value;");
        yield return Case("unary_null", Pair, "N? a=null;return (-a).HasValue?0:7;");
        yield return Case("unary_bool", "struct N{public static bool operator !(N value)=>true;}", "N? value=new N();bool? result=!value;return result.Value?7:0;");
        yield return Case("unary_complement", "struct N{public static int operator ~(N value)=>7;}", "N? value=new N();return (~value).Value;");
        yield return Case("unary_identity", "struct N{public static int operator +(N value)=>7;}", "N? value=new N();return (+value).Value;");
        yield return Case("all_binary_tokens", "struct N{public static int operator -(N a,int b)=>7;public static int operator *(N a,int b)=>7;public static int operator /(N a,int b)=>7;public static int operator %(N a,int b)=>7;public static int operator &(N a,int b)=>7;public static int operator |(N a,int b)=>7;public static int operator ^(N a,int b)=>7;public static int operator <<(N a,int b)=>7;public static int operator >>(N a,int b)=>7;public static int operator >>>(N a,int b)=>7;}", "N? a=new N();int? b=1;return (a-b).Value==7&&(a*b).Value==7&&(a/b).Value==7&&(a%b).Value==7&&(a&b).Value==7&&(a|b).Value==7&&(a^b).Value==7&&(a<<b).Value==7&&(a>>b).Value==7&&(a>>>b).Value==7?7:0;");
        yield return Case("equality_present", Equality, "N? a=new N(){Value=7};N? b=new N(){Value=7};return a==b&&!(a!=b)?7:0;");
        yield return Case("equality_nulls", Equality, "N? a=null;N? b=null;N? c=new N();return a==b&&!(a!=b)&&a!=c&&!(a==c)&&c!=a?7:0;");
        yield return Case("null_literal", Equality, "N? a=null;N? b=new N();return a==null&&null==a&&b!=null&&null!=b?7:0;");
        yield return Case("null_no_call", "struct N{public static bool operator ==(N a,N b)=>Crash();public static bool operator !=(N a,N b)=>Crash();static bool Crash(){int[] values={};return values[0]==0;}}", "N? a=null;N? b=new N();return a!=b&&a==null?7:0;");
        yield return Case("relational", "struct N{public int Value;public static bool operator <(N a,N b)=>a.Value<b.Value;public static bool operator >(N a,N b)=>a.Value>b.Value;public static bool operator <=(N a,N b)=>a.Value<=b.Value;public static bool operator >=(N a,N b)=>a.Value>=b.Value;}", "N? a=new N(){Value=3};N? b=new N(){Value=4};N? n=null;return a<b&&b>a&&a<=b&&b>=a&&!(a<n)&&!(n>b)&&!(n<=n)&&!(n>=a)?7:0;");
        yield return Case("ordinary_over_lifted", "struct N{public static int operator +(N a,int b)=>0;public static int operator +(N? a,int? b)=>7;}", "N? a=new N();int? b=0;return a+b;");
        yield return Case("declared_nullable_null", "struct N{public static bool operator ==(N? a,N? b)=>true;public static bool operator !=(N? a,N? b)=>false;}", "N? value=new N();return value==null&&null==value?7:0;");
        yield return Case("narrow_constant", "struct N{public static int operator +(N a,byte b)=>b;}", "N? a=new N();return (a+7).Value;");
        yield return Case("numeric_widen", "struct N{public static int operator +(N a,int b)=>b;}", "N? a=new N();byte? b=7;return (a+b).Value;");
        yield return Case("user_conversion", "struct A{public static implicit operator int(A value)=>4;}struct N{public int Value;public static int operator +(N a,int b)=>a.Value+b;}", "N? a=new N(){Value=3};A? b=new A();return (a+b).Value;");
        yield return Case("null_rhs", "struct N{public static int operator +(N a,int b)=>b;}", "N? a=new N();return (a+null).HasValue?0:7;");
        yield return Case("evaluate_once", Pair, "int trace=0;N? result=Next(ref trace,1,3)+Next(ref trace,2,4);return trace==12?result.Value.Value:0;", "static N? Next(ref int trace,int tag,int value){trace=trace*10+tag;return new N(){Value=value};}");
        yield return Case("both_evaluated", Pair, "int trace=0;N? result=Empty(ref trace)+Next(ref trace);return trace==12&&!result.HasValue?7:0;", "static N? Empty(ref int trace){trace=trace*10+1;return null;}static N? Next(ref int trace){trace=trace*10+2;return new N();}");
        yield return Case("generic_owner", "struct N<T>{public T Value;public static N<T> operator +(N<T> a,N<T> b)=>new(){Value=b.Value};}", "N<int>? a=new N<int>(){Value=0};N<int>? b=new N<int>(){Value=7};return Read(a,b).Value.Value;", "static N<V>? Read<V>(N<V>? a,N<V>? b)=>a+b;");
        yield return Case("frozen_signature", "struct N<T>{public static int operator +(N<T> a,T b)=>7;public static int operator +(N<T> a,int b)=>0;}", "N<int>? a=new N<int>();int? b=0;return Read(a,b).Value;", "static int? Read<V>(N<V>? a,V? b)where V:struct=>a+b;");
        yield return Case("local_function", Pair, "N? a=new N(){Value=3};N? b=new N(){Value=4};return Read(a,b,false).Value.Value;", "static N? Read<V>(N? a,N? b,V ignored){static N? Add(N? x,N? y)=>x+y;return Add(a,b);}");
        yield return Case("readonly_record", "readonly record struct N(int Value){public static N operator +(N a,N b)=>new(a.Value+b.Value);}", "N? a=new N(3);N? b=new N(4);return (a+b).Value.Value;");
        yield return Case("owned_present", "struct N{public Leaf Value;public static N operator +(N a,N b)=>new(){Value=new(){Value=a.Value.Value+b.Value.Value}};}", "N? a=new N(){Value=new(){Value=3}};N? b=new N(){Value=new(){Value=4}};N? result=a+b;N value=(N)result;return value.Value.Value;", allocations: 3);
        yield return Case("owned_missing", "struct N{public Leaf Value;public static N operator +(N a,N b)=>a;}", "N? a=new N(){Value=new(){Value=7}};N? b=null;N? result=a+b;return result.HasValue?0:7;", allocations: 1);
        yield return Case("in_owned", "struct N{public Leaf Value;public static int operator +(in N a,in N b)=>a.Value.Value+b.Value.Value;}", "N? a=new N(){Value=new(){Value=3}};N? b=new N(){Value=new(){Value=4}};int? result=a+b;N saved=(N)a;return saved.Value.Value==3?result.Value:0;", allocations: 2);
        yield return Case("tuple_paths", "struct A{public static bool operator ==(A a,A b)=>true;public static bool operator !=(A a,A b)=>false;}struct B{public static bool operator ==(B a,B b)=>true;public static bool operator !=(B a,B b)=>false;}", "A? a=new A();B? b=new B();return Read(a,b,false);", "static int Read<V>(A? a,B? b,V ignored)=>(a,b)==(a,b)?7:0;");
        yield return Case("tuple_in_owned", "struct N{public Leaf Value;public static bool operator ==(in N a,in N b)=>a.Value.Value==b.Value.Value;public static bool operator !=(in N a,in N b)=>a.Value.Value!=b.Value.Value;}", "N? a=new N(){Value=new(){Value=7}};N? b=new N(){Value=new(){Value=7}};bool same=(a,0)==(b,0);N saved=(N)a;return same?saved.Value.Value:0;", allocations: 2);
        yield return Case("interface_add", "interface I<T>where T:struct,I<T>{static abstract T operator +(T a,T b);}struct N:I<N>{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};}", "return Add<N>(new N(){Value=3},new N(){Value=4}).Value.Value;", "static T? Add<T>(T? a,T? b)where T:struct,I<T> =>a+b;");
        yield return Case("interface_null", "interface I<T>where T:struct,I<T>{static abstract T operator +(T a,T b);}struct N:I<N>{public static N operator +(N a,N b)=>a;}", "return Add<N>(null,new N()).HasValue?0:7;", "static T? Add<T>(T? a,T? b)where T:struct,I<T> =>a+b;");
        yield return Case("interface_unary", "interface I<T>where T:struct,I<T>{static abstract int operator -(T value);}struct N:I<N>{public static int operator -(N value)=>7;}", "return Read<N>(new N()).Value;", "static int? Read<T>(T? value)where T:struct,I<T> =>-value;");
        yield return Case("interface_equality", "interface I<T>where T:struct,I<T>{static abstract bool operator ==(T a,T b);static abstract bool operator !=(T a,T b);}struct N:I<N>{public static bool operator ==(N a,N b)=>true;public static bool operator !=(N a,N b)=>false;}", "return Equal<N>(new N(),new N())&&Equal<N>(null,null)?7:0;", "static bool Equal<T>(T? a,T? b)where T:struct,I<T> =>a==b;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Lifted_operators_match_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source + Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("struct A{public static implicit operator B(A value)=>new();public static implicit operator C(A value)=>new();}struct B{}struct C{}struct N{public static int operator +(in N a,in B b)=>7;public static int operator +(in N a,in C c)=>0;}", "", "N? a=new N();A? b=new A();return (a+b).Value;", "SHP3063")]
    [InlineData("class N{public static int operator +(N a,int b)=>7;}", "", "N? a=new N();return (a+1).Value;", "SHP1004")]
    [InlineData("struct N{public static Leaf operator +(N a,int b)=>new(){Value=7};}", "", "N? a=new N();Leaf? result=a+1;return 0;", "SHP1004")]
    [InlineData("struct N{public static int? operator +(N a,int b)=>7;}", "", "N? a=new N();int? result=a+1;return 0;", "SHP1004")]
    [InlineData("struct N{public static int operator ==(N a,N b)=>7;public static int operator !=(N a,N b)=>0;}", "", "N? a=new N();N? b=new N();return a==b;", "SHP1004")]
    [InlineData("struct N{public static int operator <(N a,N b)=>7;public static int operator >(N a,N b)=>0;}", "", "N? a=new N();N? b=new N();return a<b;", "SHP1004")]
    [InlineData("struct N{public Leaf Value;public static int operator +(N a,N b)=>7;}", "", "N? a=new N(){Value=new(){Value=7}};N? b=null;int? result=a+b;return a.HasValue?7:0;", "OWN2001")]
    [InlineData("struct N{public Leaf Value;public static bool operator ==(N a,N b)=>true;public static bool operator !=(N a,N b)=>false;}", "", "N? a=new N(){Value=new(){Value=7}};N? b=new N(){Value=new(){Value=7}};return (a,0)==(b,0)?7:0;", "OWN2003")]
    [InlineData(Pair, "", "N? a=new N();N? b=new N();a+=b;return 0;", "SHP1004")]
    [InlineData("interface I<T>where T:I<T>{static abstract T operator +(T a,T b);}", "static T? Bad<T>(T? a,T? b)where T:I<T> =>a+b;", "return 0;", "SHP1004")]
    public void Invalid_lifting_and_ownership_are_rejected(string types, string methods, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, methods, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Ordinary_and_lifted_calls_share_the_implementation()
    {
        var compilation = FrontendTests.Compile(Source(Pair, "",
            "N a=new(){Value=1};N b=new(){Value=2};N? c=new N(){Value=1};N? d=new N(){Value=3};return (a+b).Value+(c+d).Value.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var target = Assert.Single(compilation.Lir!.Functions, function => function.Symbol.Container == "N" && function.Symbol.SourceName.Contains("PlusToken"));
        Assert.Equal(2, compilation.Lir.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirCall>().Count(call => ReferenceEquals(call.Function, target.Symbol)));
        Assert.Equal(7, compilation.Interpret());
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "owned_present" or "owned_missing" or "in_owned" or "interface_add")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_lifted_operators(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
