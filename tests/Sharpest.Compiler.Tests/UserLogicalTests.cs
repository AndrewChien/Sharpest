using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UserLogicalTests
{
    private const string Number = "struct N{public int Value;public static bool operator true(N a)=>a.Value>0;public static bool operator false(N a)=>a.Value<0;public static N operator &(N a,N b)=>new(){Value=a.Value*10+b.Value};public static N operator |(N a,N b)=>new(){Value=a.Value*10+b.Value};}";
    private const string Contract = "interface I<T>where T:I<T>{static abstract bool operator true(in T value);static abstract bool operator false(in T value);static abstract T operator &(T a,T b);static abstract T operator |(T a,T b);}";
    private const string View = "readonly ref struct V{public ReadOnlySpan<int> Values{get;}public V(ReadOnlySpan<int> values){Values=values;}public static bool operator true(V a)=>a.Values.Length>0;public static bool operator false(V a)=>a.Values.Length==0;public static V operator &(V a,V b)=>b;public static V operator |(V a,V b)=>b;}";
    private static string Source(string types,string methods,string body)=>
        "using System;class Leaf{public int Value;}"+types+"static class Program{public static int Main(){"+body+"}"+methods+"}";
    private static object[] Case(string name,string types,string body,string methods="",int allocations=0)=>[name,Source(types,methods,body),allocations];

    public static IEnumerable<object[]> Values()
    {
        var interfaceNumber=Number.Replace("struct N","struct N:I<N>").Replace("true(N a)","true(in N a)").Replace("false(N a)","false(in N a)");
        yield return Case("if_true",Number,"if(new N(){Value=1})return 7;return 0;");
        yield return Case("if_false",Number,"if(new N(){Value=-1})return 0;return 7;");
        yield return Case("if_neither",Number,"return new N()?0:7;");
        yield return Case("while",Number,"int count=3,sum=0;while(new N(){Value=count}){sum+=count;count--;}return sum+1;");
        yield return Case("do",Number,"int count=3,sum=0;do{sum+=count;count--;}while(new N(){Value=count});return sum+1;");
        yield return Case("for",Number,"int sum=0;for(int count=3;new N(){Value=count};count--)sum+=count;return sum+1;");
        yield return Case("switch_expression",Number,"int value=1;return value switch{1 when new N(){Value=1}=>7,_=>0};");
        yield return Case("switch_statement",Number,"switch(1){case 1 when new N(){Value=1}:return 7;default:return 0;}");
        yield return Case("conditional_ref",Number,"int a=7,b=0;ref int chosen=ref(new N(){Value=1}?ref a:ref b);return chosen;");
        yield return Case("and_short",Number,"N result=new N(){Value=-1}&&Crash();return result.Value==-1?7:0;","static N Crash(){int[] a={};return new(){Value=a[0]};}");
        yield return Case("and_neither",Number,"N result=new N()&&new N(){Value=7};return result.Value;");
        yield return Case("and_long",Number,"N result=new N(){Value=1}&&new N(){Value=2};return result.Value==12?7:0;");
        yield return Case("or_short",Number,"N result=new N(){Value=1}||Crash();return result.Value==1?7:0;","static N Crash(){int[] a={};return new(){Value=a[0]};}");
        yield return Case("or_neither",Number,"N result=new N()||new N(){Value=7};return result.Value;");
        yield return Case("or_long",Number,"N result=new N(){Value=-1}||new N(){Value=17};return result.Value;");
        yield return Case("both_true",Number.Replace("a.Value>0","true").Replace("a.Value<0","true"),"N result=new N(){Value=7}&&new N();return result.Value;");
        yield return Case("condition_of_logical",Number,"if(new N()&&new N(){Value=7})return 7;return 0;");
        yield return Case("ordered_once",Number,"int trace=0;N result=Mark(ref trace,1,1)&&Mark(ref trace,2,2);return trace==12&&result.Value==12?7:0;","static N Mark(ref int trace,int tag,int value){trace=trace*10+tag;return new(){Value=value};}");
        yield return Case("ordered_skip",Number,"int trace=0;N result=Mark(ref trace,1,-1)&&Mark(ref trace,2,2);return trace==1&&result.Value==-1?7:0;","static N Mark(ref int trace,int tag,int value){trace=trace*10+tag;return new(){Value=value};}");
        yield return Case("converted_left",Number+"struct A{public static implicit operator N(A value)=>new(){Value=1};}","N result=new A()&&new N(){Value=2};return result.Value==12?7:0;");
        yield return Case("converted_right",Number+"struct A{public static implicit operator N(A value)=>new(){Value=7};}","N result=new N()&&new A();return result.Value;");
        yield return Case("conversion_skip",Number+"struct A{public static implicit operator N(A value){Leaf stamp=new();return new(){Value=7};}}","N result=new N(){Value=-1}&&new A();return result.Value==-1?7:0;");
        yield return Case("implicit_condition_precedence",Number.Insert(Number.Length-1,"public static implicit operator bool(N value)=>false;"),"return new N(){Value=1}?0:7;");
        yield return Case("user_logical_precedence",Number.Insert(Number.Length-1,"public static implicit operator bool(N value)=>false;"),"N result=new N()&&new N(){Value=7};return result.Value;");
        yield return Case("predefined_bool", "struct N{public int Value;public static implicit operator bool(N value)=>value.Value>0;}","return new N(){Value=1}&&new N(){Value=2}?7:0;");
        yield return Case("predefined_bool_skip", "struct N{public static implicit operator bool(N value)=>false;}","return new N()&&Crash()?0:7;","static N Crash(){int[] a={};int unused=a[0];return new();}");
        yield return Case("comparison_condition", "struct Answer{public static bool operator true(Answer value)=>true;public static bool operator false(Answer value)=>false;}struct N{public static Answer operator ==(N a,N b)=>new();public static Answer operator !=(N a,N b)=>new();}","return new N()==new N()?7:0;");
        yield return Case("readonly_record", "readonly record struct N(int Value){public static bool operator true(N value)=>value.Value>0;public static bool operator false(N value)=>value.Value<0;public static N operator &(N a,N b)=>b;}","N result=new N(1)&&new N(7);return result.Value;");
        yield return Case("generic_owner", "struct N<T>where T:unmanaged{public T Value;public static bool operator true(N<T> value)=>false;public static bool operator false(N<T> value)=>false;public static N<T> operator &(N<T> a,N<T> b)=>b;}","return Combine(new N<int>(){Value=3},new N<int>(){Value=7}).Value;","static N<T> Combine<T>(N<T> a,N<T> b)where T:unmanaged=>a&&b;");
        yield return Case("interface",Contract+interfaceNumber,"return Combine(new N(),new N(){Value=7}).Value;","static T Combine<T>(T a,T b)where T:I<T> =>a&&b;");
        yield return Case("interface_copy",Contract.Replace("in T value","T value")+Number.Replace("struct N","struct N:I<N>"),"return Combine(new N(),new N(){Value=7}).Value;","static T Combine<T>(T a,T b)where T:unmanaged,I<T> =>a&&b;");
        yield return Case("interface_inherited",Contract+"interface J<T>:I<T>where T:J<T>{}"+Number.Replace("struct N","struct N:J<N>").Replace("true(N a)","true(in N a)").Replace("false(N a)","false(in N a)"),"return Combine(new N(),new N(){Value=7}).Value;","static T Combine<T>(T a,T b)where T:J<T> =>a&&b;");
        yield return Case("interface_truth_frozen",Contract+interfaceNumber.Insert(interfaceNumber.Length-1,"public static implicit operator bool(N a)=>false;"),"return Read(new N(){Value=1});","static int Read<T>(T a)where T:I<T> =>a?7:0;");
        yield return Case("interface_bool_frozen","interface I<T>where T:I<T>{static abstract implicit operator bool(T value);}"+Number.Replace("struct N","struct N:I<N>").Insert(Number.Replace("struct N","struct N:I<N>").Length-1,"public static implicit operator bool(N a)=>a.Value>0;"),"return Read(new N(){Value=1},new N(){Value=2})?7:0;","static bool Read<T>(T a,T b)where T:unmanaged,I<T> =>a&&b;");
        yield return Case("local_generic",Contract+Number.Replace("struct N","struct N:I<N>").Replace("true(N a)","true(in N a)").Replace("false(N a)","false(in N a)"),"return Combine(new N(),new N(){Value=7}).Value;","static T Combine<T>(T a,T b)where T:I<T>{static T Local<V>(T x,T y,V ignored)=>x&&y;return Local(a,b,0);}");
        yield return Case("owned_condition_in","class N{public int Value;public static bool operator true(in N a)=>a.Value>0;public static bool operator false(in N a)=>a.Value<0;}","N value=new(){Value=7};return value?value.Value:0;",allocations:1);
        yield return Case("owned_condition_value","class N{public int Value;public static bool operator true(N a)=>a.Value>0;public static bool operator false(N a)=>a.Value<0;}","return new N(){Value=1}?7:0;",allocations:1);
        const string owned="class N{public int Value;public static bool operator true(in N a)=>a.Value>0;public static bool operator false(in N a)=>a.Value<0;public static N operator &(N a,N b)=>b;public static N operator |(N a,N b)=>b;}";
        yield return Case("owned_and_skip",owned,"N result=new N(){Value=-1}&&new N(){Value=2};return result.Value==-1?7:0;",allocations:1);
        yield return Case("owned_and_long",owned,"N result=new N(){Value=1}&&new N(){Value=7};return result.Value;",allocations:2);
        yield return Case("owned_or_skip",owned,"N result=new N(){Value=7}||new N(){Value=2};return result.Value;",allocations:1);
        yield return Case("owned_or_long",owned,"N result=new N(){Value=-1}||new N(){Value=7};return result.Value;",allocations:2);
        yield return Case("owned_borrowed_combine",owned.Replace("&(N a,N b)=>b","&(in N a,in N b)=>new(){Value=a.Value+b.Value}"),"N right=new(){Value=6};N result=new N(){Value=1}&&right;return result.Value==7&&right.Value==6?7:0;",allocations:3);
        yield return Case("owned_interface",Contract+owned.Replace("class N","class N:I<N>"),"return Combine(new N(){Value=1},new N(){Value=7}).Value;","static T Combine<T>(T a,T b)where T:I<T> =>a&&b;",2);
        yield return Case("owned_generic_owner","struct N<T>{public T Value;public static bool operator true(in N<T> a)=>true;public static bool operator false(in N<T> a)=>false;public static N<T> operator &(N<T> a,N<T> b)=>b;}","N<Leaf> result=Combine(new N<Leaf>(){Value=new(){Value=3}},new N<Leaf>(){Value=new(){Value=7}});return result.Value.Value;","static N<T> Combine<T>(N<T> a,N<T> b)=>a&&b;",2);
        yield return Case("truth_once",Number.Replace("=>a.Value<0;","{Leaf stamp=new();return a.Value<0;}"),"N result=new N(){Value=-1}&&new N();return result.Value==-1?7:0;",allocations:1);
        yield return Case("ref_struct",View,"int[] a={1},b={7};V result=new V(a)&&new V(b);return result.Values[0];",allocations:2);
        yield return Case("ref_struct_skip",View,"int[] a={7};V result=new V(a)||Crash();return result.Values[0];","static V Crash(){int[] a={};int unused=a[0];return new(ReadOnlySpan<int>.Empty);}",1);
        yield return Case("ref_struct_return",View,"int[] a={1},b={7};V result=Choose(new V(a),new V(b));return result.Values[0];","static V Choose(V a,V b)=>a&&b;",2);
        yield return Case("ref_struct_element_return",View,"int[] a={1},b={7};ref readonly int result=ref Choose(new V(a),new V(b));return result;","static ref readonly int Choose(V a,V b)=>ref (a&&b).Values[0];",2);
        yield return Case("nullable_explicit_truth","struct N{public int Value;public static bool operator true(N? a)=>!a.HasValue;public static bool operator false(N? a)=>a.HasValue;}","N? value=null;return value?7:0;");
        yield return Case("nullable_truth_for_logical","struct N{public int Value;public static bool operator true(N? a)=>a.HasValue&&a.Value.Value>0;public static bool operator false(N? a)=>a.HasValue&&a.Value.Value<0;public static N operator &(N a,N b)=>b;}","N result=new N(){Value=1}&&new N(){Value=7};return result.Value;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Logical_operators_match_csharp_and_resources(string name,string source,int allocations)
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

    [Theory]
    [InlineData("struct N{public static bool operator true(N a)=>true;}","","return 0;","SHP3064")]
    [InlineData("struct N{public static int operator true(N a)=>1;public static int operator false(N a)=>0;}","","return 0;","SHP3064")]
    [InlineData("struct N{public static bool operator true(ref N a)=>true;public static bool operator false(ref N a)=>false;}","","return 0;","SHP3064")]
    [InlineData(Number,"","bool result=new N();return 0;","SHP1004")]
    [InlineData(Number,"","return !new N()?7:0;","SHP1004")]
    [InlineData(Number,"","N? value=null;return value?7:0;","SHP1004")]
    [InlineData(Number,"","N? a=null,b=null;var result=a&&b;return 0;","SHP3064")]
    [InlineData("struct N{public static N operator &(N a,N b)=>a;}","","N result=new N()&&new N();return 0;","SHP3064")]
    [InlineData("struct N{public static bool operator true(N a)=>true;public static bool operator false(N a)=>false;}","","var result=new N()&&new N();return 0;","SHP1004")]
    [InlineData("struct N{public static implicit operator bool(N a)=>true;public static int operator &(N a,N b)=>7;}","","var result=new N()&&new N();return 0;","SHP3064")]
    [InlineData("struct N{public static bool operator true(N a)=>true;public static bool operator false(N a)=>false;public static int operator &(N a,N b)=>7;}","","var result=new N()&&new N();return 0;","SHP3064")]
    [InlineData("struct N{public static N operator &(N a,int b)=>a;public static bool operator true(N a)=>true;public static bool operator false(N a)=>false;}","","var result=new N()&&7;return 0;","SHP3064")]
    [InlineData("class N{public int Value;public static bool operator true(N a)=>a.Value>0;public static bool operator false(N a)=>a.Value<0;}","","N value=new();if(value){}return value.Value;","OWN2001")]
    [InlineData("class N{public static bool operator true(N a)=>true;public static bool operator false(N a)=>false;public static N operator &(N a,N b)=>b;}","","N result=new N()&&new N();return 0;","OWN2001")]
    [InlineData("interface I<T>where T:I<T>{static abstract bool operator true(T value);static abstract bool operator false(T value);static abstract T operator &(T a,T b);}","static T Bad<T>(T a,T b)where T:I<T> =>a&&b;","return 0;","OWN2001")]
    [InlineData(Contract,"static T Bad<T>(T a,T b)where T:I<T>{T result=a&&b;return a;}","return 0;","OWN2001")]
    [InlineData("", "static int Bad<T>(T value)=>value?7:0;","return 0;","SHP1004")]
    [InlineData(View,"static V Bad(){int[] a={1},b={7};return new V(a)&&new V(b);}","return 0;","SHP3010")]
    [InlineData(View,"","int[] a={1},b={7};V result=new V(a)&&new V(b);b=new[]{3};return result.Values[0];","OWN2002")]
    public void Invalid_logical_declarations_and_resources_are_rejected(string types,string methods,string body,string code)
    {
        var compilation=FrontendTests.Compile(Source(types,methods,body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,diagnostic=>diagnostic.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native()=>Values().Where(row=>(string)row[0] is "ordered_once" or "owned_and_skip" or "owned_and_long" or "owned_interface" or "ref_struct_return" or "ref_struct_element_return")
        .SelectMany(row=>new[]{false,true}.Select(optimize=>new object[]{row[0],row[1],optimize}));

    [Fact]
    public void Short_circuit_and_direct_calls_share_the_bitwise_implementation()
    {
        var compilation=FrontendTests.Compile(Source(Number,"","N a=new(){Value=1},b=new(){Value=2};N direct=a&b;N conditional=a&&b;return direct.Value==conditional.Value?7:0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var target=Assert.Single(compilation.Lir!.Functions,function=>function.Symbol.Container=="N"&&function.Symbol.SourceName.Contains("AmpersandToken"));
        Assert.Equal(2,compilation.Lir.Functions.SelectMany(function=>function.Blocks).SelectMany(block=>block.Instructions)
            .OfType<LirCall>().Count(call=>ReferenceEquals(call.Function,target.Symbol)));
        Assert.DoesNotContain(compilation.Hir!.Types,type=>type.IsInterface);
        Assert.Equal(7,compilation.Interpret());
        compilation.EmitLlvm();
    }

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_logical_operators(string name,string source,bool optimize)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5))).ExitCode);
    }
}
