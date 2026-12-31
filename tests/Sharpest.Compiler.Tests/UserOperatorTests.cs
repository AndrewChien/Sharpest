using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UserOperatorTests
{
    private const string Pair = "struct Pair{public int Value;public static Pair operator +(Pair left,Pair right)=>new(){Value=left.Value+right.Value};}";
    private static string Source(string types, string methods, string body) =>
        "using System;class Leaf{public int Value;}" + types.Replace("using System;", "", StringComparison.Ordinal) + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string body, string methods = "", int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("add", Pair, "Pair a=new(){Value=3};Pair b=new(){Value=4};return (a+b).Value;");
        yield return Case("block", Pair.Replace("=>new(){Value=left.Value+right.Value};", "{return new(){Value=left.Value+right.Value};}"), "return (new Pair(){Value=3}+new Pair(){Value=4}).Value;");
        yield return Case("overload_exact", "struct Pair{public int Value;public static Pair operator +(Pair a,int b)=>new(){Value=a.Value+b};public static Pair operator +(Pair a,byte b)=>new(){Value=0};}", "Pair value=new(){Value=3};return (value+4).Value;", "");
        yield return Case("class_owned", "class Number{public int Value;public static Number operator +(Number a,Number b)=>new(){Value=a.Value+b.Value};}", "Number a=new(){Value=3};Number b=new(){Value=4};Number result=a+b;return result.Value;", allocations: 3);
        yield return Case("class_borrowed", "class Number{public int Value;public static int operator +(in Number a,in Number b)=>a.Value+b.Value;}", "Number a=new(){Value=3};Number b=new(){Value=4};int result=a+b;return result==a.Value+b.Value?result:0;", allocations: 2);
        yield return Case("generic_owner", "struct Box<T>{public T Value;public static Box<T> operator +(Box<T> a,Box<T> b)=>new(){Value=b.Value};}", "Box<int> a=new(){Value=3};Box<int> b=new(){Value=7};return (a+b).Value;");
        yield return Case("generic_owned", "struct Box<T>{public T Value;public static Box<T> operator +(Box<T> a,Box<T> b)=>new(){Value=b.Value};}", "Box<Leaf> a=new(){Value=new(){Value=3}};Box<Leaf> b=new(){Value=new(){Value=7}};Box<Leaf> result=a+b;return result.Value.Value;", allocations: 2);
        yield return Case("generic_caller", Pair, "return Add(new Pair(){Value=3},new Pair(){Value=4},false).Value;", "static Pair Add<V>(Pair a,Pair b,V ignored)=>a+b;");
        yield return Case("generic_owner_open", "struct Box<T>{public T Value;public static Box<T> operator +(Box<T> a,Box<T> b)=>new(){Value=b.Value};}", "return Add(new Box<int>(){Value=3},new Box<int>(){Value=7}).Value;", "static Box<V> Add<V>(Box<V> a,Box<V> b)=>a+b;");
        yield return Case("record", "readonly record struct Number(int Value){public static Number operator +(Number a,Number b)=>new(a.Value+b.Value);}", "return (new Number(3)+new Number(4)).Value;");
        yield return Case("unary", "struct Number{public int Value;public static int operator -(Number a)=>-a.Value;public static int operator +(Number a)=>a.Value;public static int operator ~(Number a)=>~a.Value;public static bool operator !(Number a)=>a.Value==0;}", "Number value=new(){Value=7};return -value==-7&&~value==-8&&!new Number()?+value:0;");
        yield return Case("arithmetic", "struct Number{public int Value;public static int operator -(Number a,int b)=>a.Value-b;public static int operator *(Number a,int b)=>a.Value*b;public static int operator /(Number a,int b)=>a.Value/b;public static int operator %(Number a,int b)=>a.Value%b;}", "Number value=new(){Value=7};return value-3==4&&value*2==14&&value/2==3&&value%2==1?7:0;");
        yield return Case("bitwise_shift", "struct Number{public int Value;public static int operator &(Number a,int b)=>a.Value&b;public static int operator |(Number a,int b)=>a.Value|b;public static int operator ^(Number a,int b)=>a.Value^b;public static int operator <<(Number a,int b)=>a.Value<<b;public static int operator >>(Number a,int b)=>a.Value>>b;public static int operator >>>(Number a,int b)=>a.Value>>b;}", "Number value=new(){Value=7};return (value&3)==3&&(value|8)==15&&(value^3)==4&&(value<<1)==14&&(value>>1)==3&&(value>>>1)==3?7:0;");
        yield return Case("comparison", "struct Number{public int Value;public static bool operator ==(Number a,Number b)=>a.Value==b.Value;public static bool operator !=(Number a,Number b)=>a.Value!=b.Value;public static bool operator <(Number a,Number b)=>a.Value<b.Value;public static bool operator >(Number a,Number b)=>a.Value>b.Value;public static bool operator <=(Number a,Number b)=>a.Value<=b.Value;public static bool operator >=(Number a,Number b)=>a.Value>=b.Value;}", "Number a=new(){Value=3};Number b=new(){Value=4};return a!=b&&a<b&&b>a&&a<=b&&b>=a&&a==a?7:0;");
        yield return Case("right_owner", "struct Number{public int Value;public static int operator +(int a,Number b)=>a+b.Value;}", "return 3+new Number(){Value=4};");
        yield return Case("both_owners", "struct Left{public int Value;public static int operator +(Left a,Right b)=>a.Value+b.Value;}struct Right{public int Value;public static int operator +(int a,Right b)=>a+b.Value;}", "return new Left(){Value=3}+new Right(){Value=4};");
        yield return Case("evaluate_once", "struct Number{public int Value;public static Number operator +(Number a,Number b)=>new(){Value=a.Value+b.Value};}", "int trace=0;Number result=Mark(ref trace,1,3)+Mark(ref trace,2,4);return trace==12?result.Value:0;", "static Number Mark(ref int trace,int tag,int value){trace=trace*10+tag;return new(){Value=value};}");
        yield return Case("in_overload", "struct Number{public int Value;public static int operator +(in Number a,int b)=>a.Value+b;}", "return new Number(){Value=3}+4;");
        yield return Case("view_result", "using System;struct Number{public int[] Values;public static ReadOnlySpan<int> operator +(in Number a,int ignored)=>a.Values;}", "Number value=new(){Values=new[]{7}};ReadOnlySpan<int> view=value+0;return view[0];", allocations: 1);
        yield return Case("narrow_constant", "struct N{public static int operator +(N a,byte b)=>b;}", "return new N()+7;");
        yield return Case("target_frozen", "struct Box<T>{public int Value;public static Box<T> operator +(Box<T> a,T b)=>new(){Value=7};public static Box<T> operator +(Box<T> a,int b)=>new(){Value=0};}", "return Read(new Box<int>(),7);", "static int Read<V>(Box<V> a,V b)=>(a+b).Value;");
        yield return Case("tuple_operators", "struct A{public static bool operator ==(A a,A b)=>true;public static bool operator !=(A a,A b)=>false;}struct B{public static bool operator ==(B a,B b)=>true;public static bool operator !=(B a,B b)=>false;}", "return Read(new A(),new B(),0);", "static int Read<V>(A a,B b,V ignored)=>(a,b)==(a,b)?7:0;");
        yield return Case("tuple_constant", "struct A{public static bool operator ==(A a,byte b)=>b==7;public static bool operator !=(A a,byte b)=>b!=7;}", "return (new A(),new A())==(7,7)?7:0;");
        yield return Case("comparison_result", "struct Answer{public int Value;}struct N{public static Answer operator ==(N a,N b)=>new(){Value=7};public static Answer operator !=(N a,N b)=>new(){Value=0};}", "return (new N()==new N()).Value;");
        yield return Case("generic_record", "readonly record struct Box<T>(T Value)where T:unmanaged{public static Box<T> operator +(Box<T> a,Box<T> b)=>new(b.Value);}", "return Read(new Box<int>(3),new Box<int>(7)).Value;", "static Box<V> Read<V>(Box<V> a,Box<V> b)where V:unmanaged=>a+b;");
        yield return Case("value_over_in", "struct N{public static int operator +(N a,int b)=>b;public static int operator +(in N a,in int b)=>0;}", "return new N()+7;");
        yield return Case("nested_tuple", "struct N{public static bool operator ==(N a,byte b)=>b==7;public static bool operator !=(N a,byte b)=>b!=7;}", "return ((new N(),0),new N())==((7,0),7)?7:0;");
        yield return Case("tuple_short_circuit", "struct N{public static bool operator ==(N a,N b)=>false;public static bool operator !=(N a,N b)=>true;}struct Fail{public static bool operator ==(Fail a,Fail b)=>Crash();public static bool operator !=(Fail a,Fail b)=>!Crash();static bool Crash(){int[] values={};return values[0]==0;}}", "return (new N(),new Fail())==(new N(),new Fail())?0:7;");
        yield return Case("unary_owned", "class N{public int Value;public static int operator -(N value)=>-value.Value;}", "return -new N(){Value=-7};", allocations: 1);
        yield return Case("repeated_values", Pair, "Pair a=new(){Value=3};Pair b=new(){Value=4};return (a+b).Value+(a+b).Value==14?7:0;");
        yield return Case("tuple_borrowed", "class N{public int Value;public static bool operator ==(in N a,in N b)=>a.Value==b.Value;public static bool operator !=(in N a,in N b)=>a.Value!=b.Value;}", "N a=new(){Value=7};N b=new(){Value=7};return (a,0)==(b,0)?a.Value:0;", allocations: 2);
        yield return Case("body_local", "struct Number{public int Value;public static int operator +(Number a,Number b){static int Add(int x,int y)=>x+y;return Add(a.Value,b.Value);}}", "return new Number(){Value=3}+new Number(){Value=4};");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Operators_match_csharp_and_resources(string name, string source, int allocations)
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

    [Theory]
    [InlineData("struct N{public static int operator +(int a,int b)=>a+b;}", "SHP3064")]
    [InlineData("struct N{public int operator +(N a,N b)=>7;}", "SHP3064")]
    [InlineData("struct N{private static int operator +(N a,N b)=>7;}", "SHP3064")]
    [InlineData("struct N{public static int operator +(ref N a,N b)=>7;}", "SHP3064")]
    [InlineData("struct N{public static int operator +(N a,N b=default)=>7;}", "SHP3064")]
    [InlineData("struct N{public static void operator +(N a,N b){}}", "SHP0002")]
    [InlineData("struct N{public static bool operator ==(N a,N b)=>true;}", "SHP3064")]
    [InlineData("struct N{public static bool operator <(N a,N b)=>true;public static bool operator >(N a,int b)=>false;}", "SHP3064")]
    [InlineData("struct N{public static int operator +(N a,N b)=>7;public static bool operator +(N a,N b)=>false;}", "SHP1003")]
    [InlineData("struct N{public static N operator ++(N value)=>value;}", "SHP0002")]
    [InlineData("struct N{public static N operator checked +(N a,N b)=>a;}", "SHP0002")]
    [InlineData("interface I<T>{static abstract T operator +(T a,T b);}", "SHP3064")]
    [InlineData("readonly record struct N(int Value){public static bool operator ==(N a,N b)=>true;public static bool operator !=(N a,N b)=>false;}", "SHP1003")]
    public void Invalid_unused_declarations_are_rejected(string types, string code) => Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData("class N{public int Value;public static int operator +(N a,N b)=>a.Value+b.Value;}", "", "N a=new(){Value=3};N b=new(){Value=4};int sum=a+b;return a.Value;", "OWN2001")]
    [InlineData("struct N<T>{public T Value;public static T operator +(N<T> a,N<T> b){T saved=a.Value;T other=saved;return saved;}}", "", "return 0;", "OWN2001")]
    [InlineData("struct N{public int Value;public static N operator +(N a,N b)=>a;}", "", "N a=new();N b=new();a+=b;return 0;", "SHP0002")]
    [InlineData("struct N{public static int operator +(N a,int b)=>7;}", "", "N a=new();return a+true;", "SHP1004")]
    [InlineData("struct A{public static int operator +(A a,B b)=>3;}struct B{public static int operator +(A a,B b)=>4;}", "", "return new A()+new B();", "SHP3063")]
    [InlineData("using System;struct N{public int[] Values;public static ReadOnlySpan<int> operator +(in N a,int ignored)=>a.Values;}", "", "N value=new(){Values=new[]{7}};var view=value+0;value=new(){Values=new[]{3}};return view[0];", "OWN2002")]
    [InlineData("struct N{public static int operator +(N a,int b)=>b;}", "", "N? value=new N();return value+7;", "SHP1004")]
    [InlineData("class N{public int Value;public static bool operator ==(N a,N b)=>a.Value==b.Value;public static bool operator !=(N a,N b)=>a.Value!=b.Value;}", "", "N a=new(){Value=7};return (a,0)==(a,0)?7:0;", "OWN2001")]
    [InlineData("struct N{public static int operator +(N a,int b)=>b;}", "static int Bad<T>(T a,T b)=>a+b;", "return 0;", "SHP1004")]
    [InlineData("readonly record struct N<T>(T Value){public static N<T> operator +(N<T> a,N<T> b)=>new(b.Value);}", "", "return 0;", "OWN2003")]
    [InlineData("struct Answer{public int Value;}struct N{public static Answer operator ==(N a,N b)=>new(){Value=7};public static Answer operator !=(N a,N b)=>new(){Value=0};}", "", "return (new N(),0)==(new N(),0)?7:0;", "SHP1004")]
    public void Invalid_calls_and_open_bodies_are_rejected(string types, string methods, string body, string code) =>
        Reject(Source(types, methods, body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "class_owned" or "generic_owner_open" or "view_result")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_values(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
