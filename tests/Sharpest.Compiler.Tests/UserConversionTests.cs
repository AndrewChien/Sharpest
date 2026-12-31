using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UserConversionTests
{
    private const string Number = "struct N{public int Value;public static implicit operator N(int value)=>new(){Value=value};public static explicit operator int(N value)=>value.Value;}";
    private static string Source(string types, string methods, string body) =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string body, string methods = "", int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("implicit_local", Number, "N value=7;return (int)value;");
        yield return Case("explicit_implicit", Number, "N value=(N)7;return (int)value;");
        yield return Case("implicit_return", Number, "return (int)Make();", "static N Make()=>7;");
        yield return Case("assignment", Number, "N value=3;value=7;return (int)value;");
        yield return Case("argument", Number, "return Read(7);", "static int Read(N value)=>(int)value;");
        yield return Case("constructor", Number + "struct Box{public N Value;public Box(N value){Value=value;}}", "Box box=new(7);return (int)box.Value;");
        yield return Case("constructor_overload", Number + "struct Box{public int Value;public Box(N value){Value=(int)value;}public Box(bool ignored){Value=0;}}", "return new Box(7).Value;");
        yield return Case("overload_exact", Number, "return Read(7);", "static int Read(int value)=>value;static int Read(N value)=>0;");
        yield return Case("overload_conversion", Number, "return Read(7);", "static int Read(N value)=>(int)value;static int Read(bool value)=>0;");
        yield return Case("generic_owner", "struct Box<T>{public T Value;public static implicit operator Box<T>(T value)=>new(){Value=value};public static explicit operator T(Box<T> value)=>value.Value;}", "return (int)Make(7);", "static Box<V> Make<V>(V value)=>value;");
        yield return Case("generic_owned", "struct Box<T>{public T Value;public static implicit operator Box<T>(T value)=>new(){Value=value};public static explicit operator T(Box<T> value)=>value.Value;}", "Box<Leaf> value=Make(new Leaf(){Value=7});Leaf result=(Leaf)value;return result.Value;", "static Box<V> Make<V>(V value)=>value;", 1);
        yield return Case("record", "readonly record struct N(int Value){public static implicit operator N(int value)=>new(value);public static explicit operator int(N value)=>value.Value;}", "N value=7;return (int)value;");
        yield return Case("source_conversion", "struct N{public int Value;public static implicit operator int(N value)=>value.Value;}", "int value=new N(){Value=7};return value;");
        yield return Case("owned_input", "class N{public int Value;public static explicit operator int(N value)=>value.Value;}", "N value=new(){Value=7};return (int)value;", allocations: 1);
        yield return Case("owned_result", "class N{public int Value;public static implicit operator N(int value)=>new(){Value=value};}", "N value=7;return value.Value;", allocations: 1);
        yield return Case("in_input", "class N{public int Value;public static explicit operator int(in N value)=>value.Value;}", "N value=new(){Value=7};return (int)value==value.Value?7:0;", allocations: 1);
        yield return Case("pre_widen", "struct N{public int Value;public static implicit operator N(int value)=>new(){Value=value};}", "byte input=7;N value=input;return value.Value;");
        yield return Case("pre_narrow", "struct N{public int Value;public static explicit operator N(byte value)=>new(){Value=value};}", "int input=7;return ((N)input).Value;");
        yield return Case("post_widen", "struct N{public static implicit operator byte(N value)=>7;}", "int value=new N();return value;");
        yield return Case("post_narrow", "struct N{public static explicit operator int(N value)=>263;}", "return (byte)new N();");
        yield return Case("implicit_nullable", Number, "N? value=7;return (int)value.Value;");
        yield return Case("array", Number, "N[] values={3,7};return (int)values[1];", allocations: 1);
        yield return Case("tuple_literal", Number, "(N value,int other) pair=(7,0);return (int)pair.value;");
        yield return Case("tuple_value", Number, "(int,int) input=(7,0);(N value,int other) pair=input;return (int)pair.value;");
        yield return Case("conditional", Number, "N value=true?7:3;return (int)value;");
        yield return Case("evaluate_once", "struct N{public int Value;public static implicit operator N(int value)=>new(){Value=value};}", "int calls=0;N value=Next(ref calls);return calls==1?value.Value:0;", "static int Next(ref int calls){calls+=1;return 7;}");
        yield return Case("operator_argument", Number + "struct Other{public static int operator +(Other a,N b)=>(int)b;}", "return new Other()+7;");
        yield return Case("local_function", Number, "return Read(false);", "static int Read<V>(V ignored){static N Make()=>7;return (int)Make();}");
        yield return Case("view_result", "struct N{public int[] Values;public static implicit operator ReadOnlySpan<int>(in N value)=>value.Values;}", "N value=new(){Values=new[]{7}};ReadOnlySpan<int> view=value;return view[0];", allocations: 1);
        yield return Case("block_body", "struct N{public int Value;public static implicit operator N(int value){return new(){Value=value};}}", "N value=7;return value.Value;");
        yield return Case("pre_source_choice", "struct N{public int Value;public static implicit operator N(byte value)=>new(){Value=value};public static implicit operator N(int value)=>new(){Value=0};}", "byte input=7;N value=input;return value.Value;");
        yield return Case("post_target_choice", "struct N{public static implicit operator byte(N value)=>0;public static implicit operator int(N value)=>7;}", "int value=new N();return value;");
        yield return Case("tuple_paths", "struct A{public static implicit operator int(A value)=>3;}struct B{public static implicit operator int(B value)=>4;}", "return Read(new A(),new B(),false);", "static int Read<V>(A a,B b,V ignored){(int,int) pair=(a,b);return pair.Item1+pair.Item2;}");
        yield return Case("tuple_existing_paths", "struct A{public static implicit operator int(A value)=>3;}struct B{public static implicit operator int(B value)=>4;}", "return Read((new A(),new B()),false);", "static int Read<V>((A,B) input,V ignored){(int,int) pair=input;return pair.Item1+pair.Item2;}");
        yield return Case("lifted_present", "struct N{public static implicit operator int(N value)=>7;}", "N? input=new N();int? result=input;return result.Value;");
        yield return Case("lifted_null", "struct N{public static implicit operator int(N value){int[] fail={};return fail[0];}}", "N? input=null;int? result=input;return result.HasValue?0:7;");
        yield return Case("lifted_explicit", "struct N{public static explicit operator int(N value)=>263;}", "N? input=new N();byte? result=(byte?)input;return result.Value;");
        yield return Case("nullable_unwrap", "struct N{public static explicit operator int(N value)=>7;}", "N? input=new N();return (int)input;");
        yield return Case("nullable_declared", "struct N{public static implicit operator int(N? value)=>7;}", "N? input=null;int result=input;return result;");
        yield return Case("nullable_output", "struct N{public int Value;public static implicit operator N?(int value)=>new N(){Value=value};}", "N? result=7;return result.Value.Value;");
        yield return Case("explicit_source_ranking", "struct N{public int Value;public static explicit operator N(byte value)=>new(){Value=0};public static explicit operator N(int value)=>new(){Value=value};}", "char input=(char)7;return ((N)input).Value;");
        yield return Case("explicit_target_ranking", "struct N{public static explicit operator byte(N value)=>0;public static explicit operator int(N value)=>7;}", "return (char)new N();");
        yield return Case("frozen_input", "struct Box<T>{public int Value;public static implicit operator Box<T>(T value)=>new(){Value=7};public static implicit operator Box<T>(int value)=>new(){Value=0};}", "return Make(7).Value;", "static Box<V> Make<V>(V value)=>value;");
        yield return Case("frozen_output", "struct Box<T>{public T Value;public static explicit operator T(Box<T> value)=>value.Value;public static explicit operator int(Box<T> value)=>0;}", "return Read(new Box<int>(){Value=7});", "static V Read<V>(Box<V> value)=>(V)value;");
        yield return Case("deconstruct_paths", "struct A{public static implicit operator int(A value)=>3;}struct B{public static implicit operator int(B value)=>4;}", "return Read((new A(),new B()),false);", "static int Read<V>((A,B) input,V ignored){(int a,int b)=input;return a+b;}");
        yield return Case("deconstruct_assignment", "struct A{public static implicit operator int(A value)=>3;}struct B{public static implicit operator int(B value)=>4;}", "return Read((new A(),new B()),false);", "static int Read<V>((A,B) input,V ignored){int a=0;int b=0;(a,b)=input;return a+b;}");
        yield return Case("overload_target_ranking", "struct A{public static implicit operator A(int value)=>new();public static implicit operator B(A value)=>new();}struct B{public static implicit operator B(int value)=>new();}", "return Read(7);", "static int Read(A value)=>7;static int Read(B value)=>0;");
        yield return Case("condition", "struct N{public static implicit operator bool(N value)=>true;}", "N value=new();if(value)return 7;return 0;");
        yield return Case("builtin_arithmetic", "struct N{public int Value;public static implicit operator int(N value)=>value.Value;}", "N value=new(){Value=3};return value+4;");
        yield return Case("builtin_unary", "struct N{public static implicit operator int(N value)=>-7;}", "return -new N();");
        yield return Case("builtin_logical", "struct N{public static implicit operator bool(N value)=>true;}", "return new N()&&true?7:0;");
        yield return Case("builtin_fallback", "struct N{public static implicit operator int(N value)=>3;public static int operator +(N value,bool ignored)=>0;}", "return new N()+4;");
        yield return Case("builtin_short_circuit", "struct N{public static implicit operator bool(N value)=>false;}", "return new N()&&Crash()?0:7;", "static bool Crash(){int[] values={};return values[0]==0;}");
        yield return Case("tuple_builtin_paths", "struct A{public static implicit operator int(A value)=>3;}struct B{public static implicit operator int(B value)=>4;}", "return Read(new A(),new B(),false);", "static int Read<V>(A a,B b,V ignored)=>(a,b)==(3,4)?7:0;");
        yield return Case("declared_over_lifted", "struct N{public static implicit operator int(N value)=>0;public static implicit operator int?(N? value)=>7;}", "N? input=new N();int? result=input;return result.Value;");
        yield return Case("owning_lifted", "struct N{public Leaf Value;public static implicit operator int(N value)=>value.Value.Value;}", "N? input=new N(){Value=new(){Value=7}};int? result=input;return result.Value;", allocations: 1);
        yield return Case("numeric_cast_nullable", "", "int? input=263;byte? result=(byte?)input;return result.Value;");
        yield return Case("identity_cast", Number, "N value=7;N result=(N)value;return (int)result;");
        yield return Case("frozen_identity", "struct N<T>{public int Value;public static implicit operator N<int>(N<T> value)=>new(){Value=7};}", "return Read(new N<int>(){Value=0}).Value;", "static N<int> Read<V>(N<V> value)=>value;");
        yield return Case("frozen_explicit_identity", "struct N<T>{public int Value;public static explicit operator N<int>(N<T> value)=>new(){Value=7};}", "return Read(new N<int>(){Value=0}).Value;", "static N<int> Read<V>(N<V> value)=>(N<int>)value;");
        yield return Case("lifted_owned_result", "struct N{public static implicit operator Box(N value)=>new(){Value=new(){Value=7}};}struct Box{public Leaf Value;}", "N? input=new N();Box? result=input;Box value=(Box)result;return value.Value.Value;", allocations: 1);
        yield return Case("enum_nullable_result", "enum E{Seven=7}struct N{public static implicit operator E(N value)=>E.Seven;}", "E? value=new N();return (int)value.Value;");
        yield return Case("borrowed_aggregate", "readonly ref struct View{public readonly ReadOnlySpan<int> Data;public View(ReadOnlySpan<int> data){Data=data;}public static implicit operator View(ReadOnlySpan<int> data)=>new(data);}", "int[] values={7};ReadOnlySpan<int> input=values;View view=input;return view.Data[0];", allocations: 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Conversions_match_csharp_and_resources(string name, string source, int allocations)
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
    [InlineData("struct N{public static implicit operator N(int a,int b)=>new();}", "SHP3065")]
    [InlineData("struct N{public static implicit operator int(int a)=>a;}", "SHP3065")]
    [InlineData("struct N{public static implicit operator N(N a)=>a;}", "SHP3065")]
    [InlineData("struct N{private static implicit operator N(int a)=>new();}", "SHP3065")]
    [InlineData("struct N{public implicit operator N(int a)=>new();}", "SHP3065")]
    [InlineData("struct N{public static explicit operator N(ref int a)=>new();}", "SHP3065")]
    [InlineData("struct N{public static implicit operator N(int a=7)=>new();}", "SHP3065")]
    [InlineData("struct N{public static implicit operator N(int a)=>new();public static explicit operator N(int b)=>new();}", "SHP1003")]
    [InlineData("struct N{public static implicit operator N(int a)=>new();public static implicit operator N(in int b)=>new();}", "SHP1003")]
    [InlineData("interface I<T>where T:I<T>{static abstract implicit operator T(int value);}", "SHP0002")]
    [InlineData("struct N{public static explicit operator checked int(N value)=>7;}", "SHP0002")]
    public void Invalid_unused_declarations_are_rejected(string types, string code) => Reject(Source(types, "", "return 0;"), code);

    [Theory]
    [InlineData("struct N{public static explicit operator N(int a)=>new();}", "", "N value=7;return 0;", "SHP1004")]
    [InlineData(Number, "static int Read(ref N value)=>0;", "int value=7;return Read(ref value);", "SHP1004")]
    [InlineData("class N{public int Value;public static explicit operator int(N value)=>value.Value;}", "", "N value=new(){Value=7};int result=(int)value;return value.Value;", "OWN2001")]
    [InlineData("struct N{public int[] Values;public static implicit operator ReadOnlySpan<int>(in N value)=>value.Values;}", "", "N value=new(){Values=new[]{7}};ReadOnlySpan<int> view=value;value=new(){Values=new[]{3}};return view[0];", "OWN2002")]
    [InlineData("struct N{public static implicit operator ReadOnlySpan<int>(N value){int[] values={7};return values;}}", "", "return 0;", "SHP3010")]
    [InlineData("struct A{public static implicit operator int(A a)=>3;}struct B{public static implicit operator B(int a)=>new();}", "", "B value=new A();return 0;", "SHP1004")]
    [InlineData("struct A{public static implicit operator B(A a)=>new();}struct B{public static implicit operator B(A a)=>new();}", "", "B value=new A();return 0;", "SHP3066")]
    [InlineData("struct Box<T>{public T Value;public static explicit operator T(Box<T> value){T first=value.Value;T second=first;return first;}}", "", "return 0;", "OWN2001")]
    [InlineData("", "static int Bad<T>(T value)=>(int)value;", "return 0;", "SHP1004")]
    [InlineData("struct N{public static explicit operator N(byte value)=>new();public static explicit operator N(char value)=>new();}", "", "int value=7;N result=(N)value;return 0;", "SHP3066")]
    [InlineData("struct N{public static implicit operator int(N value)=>7;public static implicit operator bool(N value)=>true;}", "", "return new N()==new N()?7:0;", "SHP3066")]
    [InlineData(Number, "static int Read(in N value)=>0;", "int value=7;return Read(in value);", "SHP1004")]
    [InlineData("", "", "int? input=7;bool? result=input;return 0;", "SHP1004")]
    [InlineData("class N{public static implicit operator int(in N value)=>7;}", "", "N? input=new N();int? result=input;return 0;", "SHP1004")]
    [InlineData("struct A{public static implicit operator int(A value)=>7;}struct B{public static implicit operator B(int value)=>new();}", "", "A? input=new A();B? result=input;return 0;", "SHP1004")]
    public void Invalid_calls_and_open_bodies_are_rejected(string types, string methods, string body, string code) => Reject(Source(types, methods, body), code);

    private static void Reject(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "generic_owned" or "view_result" or "frozen_identity" or "lifted_owned_result")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_conversions(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
