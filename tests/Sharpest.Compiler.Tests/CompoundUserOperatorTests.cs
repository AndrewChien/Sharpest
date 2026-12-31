using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CompoundUserOperatorTests
{
    private const string Number = "struct N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}";
    private static string Source(string types, string methods, string body) =>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string types, string body, string methods = "", int allocations = 0) =>
        [name, Source(types, methods, body), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("local", Number, "N value=new(){Value=3};N result=value+=4;return value.Value==7?result.Value:0;");
        yield return Case("right_replaces", Number, "N value=new(){Value=3};N result=value+=Replace(ref value);return value.Value==7?result.Value:0;", "static int Replace(ref N value){value=new(){Value=99};return 4;}");
        yield return Case("copy_in", "struct N{public int Value;public static N operator +(in N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};value+=4;return value.Value;");
        yield return Case("field", Number+"class Box{public N Value;}", "Box box=new(){Value=new(){Value=3}};box.Value+=4;return box.Value.Value;", allocations: 1);
        yield return Case("struct_field", Number+"struct Box{public N Value;}", "Box box=new(){Value=new(){Value=3}};box.Value+=4;return box.Value.Value;");
        yield return Case("property", Number+"class Box{public N Value{get;set;}}", "Box box=new(){Value=new(){Value=3}};box.Value+=4;return box.Value.Value;", allocations: 1);
        yield return Case("array", Number, "int calls=0;N[] values={new(){Value=3}};N result=values[Index(ref calls)]+=4;return calls==1?result.Value:0;", "static int Index(ref int calls){calls++;return 0;}", 1);
        yield return Case("ref_return_once", Number, "int calls=0;N value=new(){Value=3};Get(ref value,ref calls)+=4;return calls==1?value.Value:0;", "static ref N Get(ref N value,ref int calls){calls++;return ref value;}");
        yield return Case("ref_parameter", Number, "N value=new(){Value=3};N result=Add(ref value,4);return value.Value==7?result.Value:0;", "static N Add(ref N value,int right)=>value+=right;");
        yield return Case("ref_alias", Number, "N value=new(){Value=3};ref N alias=ref value;alias+=4;return value.Value;");
        yield return Case("span", Number, "N[] values={new(){Value=3}};Span<N> view=values;view[0]+=4;return values[0].Value;", allocations: 1);
        yield return Case("list", Number, "List<N> values=new(1);values.Add(new(){Value=3});values[0]+=4;return values[0].Value;", allocations: 1);
        yield return Case("narrow_operand", "struct N{public static N operator +(N a,byte b)=>new(){Value=b};public int Value;}", "N value=new();value+=7;return value.Value;");
        yield return Case("output_conversion", "struct Result{public int Value;public static implicit operator N(Result value)=>new(){Value=value.Value};}struct N{public int Value;public static Result operator +(N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};value+=4;return value.Value;");
        yield return Case("right_owner", "struct N{public int Value;public static int operator +(int a,N b)=>a+b.Value;}", "int value=3;value+=new N(){Value=4};return value;");
        yield return Case("byte_right_owner", "struct N{public static byte operator +(byte a,N b)=>(byte)7;}", "byte value=3;value+=new N();return value;");
        yield return Case("generic_owner", "struct N<T>{public T Value;public static N<T> operator +(N<T> a,T b)=>new(){Value=b};}", "N<int> value=new(){Value=3};Add(ref value,7);return value.Value;", "static void Add<V>(ref N<V> value,V other){value+=other;}");
        yield return Case("frozen", "struct N<T>{public int Value;public static N<T> operator +(N<T> a,T b)=>new(){Value=7};public static N<T> operator +(N<T> a,int b)=>new(){Value=0};}", "N<int> value=new();return Add(ref value,0).Value;", "static N<V> Add<V>(ref N<V> value,V other)=>value+=other;");
        yield return Case("interface", "interface I<T>where T:I<T>{static abstract T operator +(T a,T b);}struct N:I<N>{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};}", "N value=new(){Value=3};N other=new(){Value=4};Add(ref value,other);return value.Value;", "static void Add<T>(ref T value,T other)where T:I<T>{value+=other;}");
        yield return Case("nullable_present", Number, "N? value=new N(){Value=3};N? result=value+=4;return value.Value.Value==7?result.Value.Value:0;");
        yield return Case("nullable_missing", Number, "int calls=0;N? value=null;value+=Next(ref calls);return calls==1&&!value.HasValue?7:0;", "static int Next(ref int calls){calls++;return 4;}");
        yield return Case("nullable_rhs_null", Number, "N? value=new N(){Value=3};value+=null;return !value.HasValue?7:0;");
        yield return Case("nullable_declared", "struct N{public int Value;public static N? operator +(N? a,int? b)=>new N(){Value=7};}", "N? value=null;value+=null;return value.Value.Value;");
        yield return Case("nullable_interface", "interface I<T>where T:struct,I<T>{static abstract T operator +(T a,T b);}struct N:I<N>{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};}", "N? value=new N(){Value=3};Add(ref value,new N(){Value=4});return value.Value.Value;", "static void Add<T>(ref T? value,T? other)where T:struct,I<T>{value+=other;}");
        yield return Case("owned_class", "class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};value+=4;return value.Value;", allocations: 2);
        yield return Case("owned_struct", "struct N{public Leaf Value;public static N operator +(N a,int b)=>new(){Value=new(){Value=a.Value.Value+b}};}", "N value=new(){Value=new(){Value=3}};value+=4;return value.Value.Value;", allocations: 2);
        yield return Case("owned_in", "class N{public int Value;public static N operator +(in N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};value+=4;return value.Value;", allocations: 2);
        yield return Case("owned_result_moves", "class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};N result=value+=4;return result.Value;", allocations: 2);
        yield return Case("owned_result_borrows", "class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};int result=Read(value+=4);return value.Value==7?result:0;", "static int Read(in N value)=>value.Value;", 2);
        yield return Case("owned_field", "class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}class Box{public N Value;}", "Box box=new(){Value=new(){Value=3}};box.Value+=4;return box.Value.Value;", allocations: 3);
        yield return Case("nullable_owned", "struct N{public Leaf Value;public static N operator +(N a,int b)=>new(){Value=new(){Value=a.Value.Value+b}};}", "N? value=new N(){Value=new(){Value=3}};value+=4;N result=(N)value;return result.Value.Value;", allocations: 2);
        yield return Case("nullable_owned_missing", "struct N{public Leaf Value;public static N operator +(N a,int b)=>a;}", "N? value=new N(){Value=new(){Value=3}};value+=null;return value.HasValue?0:7;", allocations: 1);
        yield return Case("owned_in_array", "struct N{public Leaf Value;public static N operator +(in N a,int b)=>new(){Value=new(){Value=a.Value.Value+b}};}", "N[] values={new(){Value=new(){Value=3}}};values[0]+=4;return values[0].Value.Value;", allocations: 3);
        yield return Case("owned_property", "class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}class Box{public N Value{get;set;}}", "Box box=new(){Value=new(){Value=3}};box.Value+=4;return box.Value.Value;", allocations: 3);
        yield return Case("owned_nested", "class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "N first=new(){Value=1};N second=new(){Value=2};first+=(second+=4).Value;return first.Value;", allocations: 4);
        yield return Case("owned_loop", "class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};for(int i=0;i<4;i++)value+=1;return value.Value;", allocations: 5);
        yield return Case("owned_generic", "struct N<T>{public T Value;public static N<T> operator +(N<T> a,T b)=>new(){Value=b};}", "N<Leaf> value=new(){Value=new(){Value=3}};Add(ref value,new Leaf(){Value=7});return value.Value.Value;", "static void Add<V>(ref N<V> value,V other){value+=other;}", 2);
        yield return Case("owned_interface", "interface I<T>where T:I<T>{static abstract T operator +(T a,int b);}class N:I<N>{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "N value=new(){Value=3};Add(ref value,4);return value.Value;", "static void Add<T>(ref T value,int other)where T:I<T>{value+=other;}", 2);
        yield return Case("nullable_in_owned", "struct N{public Leaf Value;public static N operator +(in N a,int b)=>new(){Value=new(){Value=a.Value.Value+b}};}", "N? value=new N(){Value=new(){Value=3}};value+=4;N result=(N)value;return result.Value.Value;", allocations: 2);
        yield return Case("nullable_in_owned_array", "struct N{public Leaf Value;public static N operator +(in N a,int b)=>new(){Value=new(){Value=a.Value.Value+b}};}", "N?[] values={new N(){Value=new(){Value=3}}};values[0]+=4;return Read(values[0]);", "static int Read(in N? value)=>value?.Value.Value??0;", 3);
        yield return Case("nullable_output_conversion", "struct Result{public int Value;public static implicit operator N(Result value)=>new(){Value=value.Value};}struct N{public int Value;public static Result operator +(N a,int b)=>new(){Value=a.Value+b};}", "N? value=new N(){Value=3};value+=4;return value.Value.Value;");
        yield return Case("output_conversion_frozen", "struct N<T>where T:unmanaged{public int Value;public static T operator +(N<T> a,int b)=>default(T);public static implicit operator N<T>(T value)=>new(){Value=7};public static implicit operator N<T>(int value)=>new(){Value=0};}", "N<int> value=new();Add(ref value);return value.Value;", "static void Add<V>(ref N<V> value)where V:unmanaged{value+=4;}");
        yield return Case("interface_frozen", "interface I<T,V>where T:I<T,V>{static abstract T operator +(T value,V other);}struct N<V>:I<N<V>,V>{public int Value;public static N<V> operator +(N<V> value,V other)=>new(){Value=7};public static N<V> operator +(N<V> value,int other)=>new(){Value=0};}", "N<int> value=new();Add<N<int>,int>(ref value,0);return value.Value;", "static void Add<T,V>(ref T value,V other)where T:I<T,V>{value+=other;}");
        yield return Case("left_conversion", "struct A{public int Value;public static implicit operator B(A value)=>new(){Value=value.Value};public static implicit operator A(B value)=>new(){Value=value.Value};}struct B{public int Value;public static B operator +(A value,B other)=>new(){Value=value.Value+other.Value};}", "A value=new(){Value=3};value+=new B(){Value=4};return value.Value;");
        yield return Case("enum_target", "enum E{Zero=0,Seven=7}struct N{public static E operator +(E value,N other)=>E.Seven;}", "E value=E.Zero;value+=new N();return (int)value;");
        yield return Case("receiver_index_rhs_order", Number+"class Box{public N[] Values;public ref N Get(ref int trace){trace=trace*10+1;return ref Values[Index(ref trace)];}static int Index(ref int trace){trace=trace*10+2;return 0;}}", "int trace=0;Box box=new(){Values=new[]{new N(){Value=3}}};box.Get(ref trace)+=Next(ref trace);return trace==123?box.Values[0].Value:0;", "static int Next(ref int trace){trace=trace*10+3;return 4;}", 2);
        yield return Case("nullable_target_once", Number, "int calls=0;N?[] values={new N(){Value=3}};values[Index(ref calls)]+=4;return calls==1?values[0].Value.Value:0;", "static int Index(ref int calls){calls++;return 0;}", 1);
        yield return Case("nullable_in_copy_snapshot", "struct N{public int Value;public static N operator +(in N a,int b)=>new(){Value=a.Value+b};}", "N? value=new N(){Value=3};value+=Replace(ref value);return value.Value.Value;", "static int Replace(ref N? value){value=new N(){Value=99};return 4;}");
        yield return Case("compound_pair", "struct N{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};}", "N a=new(){Value=3};N b=new(){Value=4};a+=b;return a.Value;");
        yield return Case("nullable_compound_pair", "struct N{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};}", "N? a=new N(){Value=3};N? b=new N(){Value=4};a+=b;return a.Value.Value;");
        yield return Case("borrowed_input_conversion", "class N{public int Value;public static implicit operator B(in N a)=>new(){Value=a.Value};public static implicit operator N(B a)=>new(){Value=a.Value};}struct B{public int Value;}struct R{public static B operator +(B a,R other)=>new(){Value=a.Value+4};}", "N value=new(){Value=3};value+=new R();return value.Value;", allocations: 2);
        yield return Case("in_property", "struct N{public int Value;public static N operator +(in N a,int b)=>new(){Value=a.Value+b};}class Box{public N Value{get;set;}}", "Box box=new(){Value=new(){Value=3}};box.Value+=4;return box.Value.Value;", allocations: 1);
        yield return Case("disjoint_field_rhs", Number+"class Box{public N Value;public int Other;}", "Box box=new(){Value=new(){Value=3}};box.Value+=(box.Other=4);return box.Other==4?box.Value.Value:0;", allocations: 1);
        yield return Case("read_old_copy", Number, "N value=new(){Value=3};value+=value.Value+1;return value.Value;");
        yield return Case("interface_local", "interface I<T>where T:I<T>{static abstract T operator +(T a,T b);}struct N:I<N>{public int Value;public static N operator +(N a,N b)=>new(){Value=a.Value+b.Value};}", "return Add(new N(){Value=3},new N(){Value=4}).Value;", "static T Add<T>(T a,T b)where T:I<T>{a+=b;return a;}");
        yield return Case("owned_property_in", "class N{public int Value;public static N operator +(in N a,int b)=>new(){Value=a.Value+b};}class Box{public N Value{get;set;}}", "Box box=new(){Value=new(){Value=3}};box.Value+=4;return box.Value.Value;", allocations: 3);
        yield return Case("copy_result_snapshot", Number, "N value=new(){Value=3};N result=value+=4;value.Value=99;return result.Value;");
        yield return Case("out_initialized", Number, "Set(out N result);return result.Value;", "static void Set(out N value){value=new(){Value=3};value+=4;}");
        yield return Case("rhs_user_conversion", "struct A{public static implicit operator int(A value)=>4;}"+Number, "N value=new(){Value=3};value+=new A();return value.Value;");
        foreach (var token in new[] {"-", "*", "/", "%", "&", "|", "^", "<<", ">>", ">>>"})
            yield return Case("token_"+token, "struct N{public int Value;public static N operator "+token+"(N a,int b)=>new(){Value=7};}", "N value=new();value"+token+"=1;return value.Value;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Compound_values_and_resources_match(string name, string source, int allocations)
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
    [InlineData("struct N{public static int operator +(N a,int b)=>7;public static explicit operator N(int a)=>new();}", "", "N value=new();value+=4;return 0;", "SHP1004")]
    [InlineData(Number, "", "N value;value+=4;return 0;", "SHP2001")]
    [InlineData(Number, "static void Bad(out N value){value+=4;}", "return 0;", "SHP2001")]
    [InlineData(Number, "static void Bad(in N value){value+=4;}", "return 0;", "SHP3006")]
    [InlineData(Number+"class Box{public N Value{get;}}", "", "Box box=new();box.Value+=4;return 0;", "SHP3004")]
    [InlineData(Number, "", "N[] values={new()};ReadOnlySpan<N> view=values;view[0]+=4;return 0;", "SHP3006")]
    [InlineData(Number, "static int Grow(ref List<N> values){values.Add(new());return 4;}", "List<N> values=new(1);values.Add(new());values[0]+=Grow(ref values);return 0;", "OWN2002")]
    [InlineData("class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "", "N value=new();N result=value+=4;return value.Value;", "OWN2001")]
    [InlineData("class N{public int Value;public static N operator +(in N a,int b)=>new(){Value=a.Value+b};}", "static int Replace(ref N value){value=new();return 4;}", "N value=new();value+=Replace(ref value);return 0;", "OWN2002")]
    [InlineData("class N{public int Value;public static N operator +(N a,int b)=>new(){Value=a.Value+b};}", "static int Read(in N value)=>value.Value;", "N value=new();value+=Read(value);return 0;", "OWN2001")]
    [InlineData("struct N{public Leaf Value;public static N operator +(N a,int b)=>a;}", "", "N[] values={new(){Value=new()}};values[0]+=4;return 0;", "SHP3014")]
    [InlineData("struct N{public int Value;public static N operator +(in N a,int b)=>new(){Value=a.Value+b};}", "static int Replace(ref N value){value=new(){Value=99};return 4;}", "N value=new(){Value=3};value+=Replace(ref value);return 0;", "OWN2002")]
    [InlineData(Number+"class Box{public N Value;}", "static int Replace(ref Box box){box=new();return 4;}", "Box box=new();box.Value+=Replace(ref box);return 0;", "OWN2002")]
    [InlineData("interface I<T>where T:I<T>{static abstract T operator +(T a,T b);}", "static T Bad<T>(ref T value,T other)where T:I<T> =>value+=other;", "return 0;", "OWN2001")]
    [InlineData(Number, "", "N? value=new N();value+=default;return 0;", "SHP1004")]
    [InlineData(Number, "", "N value=new();ref N alias=ref(value+=4);return 0;", "SHP3008")]
    public void Invalid_compounds_are_rejected(string types, string methods, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, methods, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "ref_return_once" or "nullable_owned" or "owned_in_array" or "owned_interface" or "output_conversion_frozen")
        .SelectMany(row => new[] {false,true}.Select(optimize => new object[] {row[0], row[1], optimize}));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_compound_updates(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
