using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NamedArgumentTests
{
    internal static string Source(string body,string methods="",string types="")=>"""
        using System;
        public class Leaf {public int Value;}
        public struct Ops {
            public int Bias;
            public int Adjust(int first,int second){Bias++;return first*10+second;}
            public readonly T Pick<T>(T first,T second,bool left)=>left?first:second;
            public readonly int Forward(int x,int y)=>Pick(second:y,first:x,left:true);
        }
        public struct Holder<T> {
            public T Value;
            public readonly U Pick<U>(U first,U second,bool left)=>left?first:second;
        }
        """+types+"static class Program {"+"""
            static int Digits(int first,int second,int third)=>first*100+second*10+third;
            static int Mark(ref int trace,int digit){trace=trace*10+digit;return digit;}
            static int Index(ref int trace){trace=trace*10+1;return 0;}
            static int Mixed(int number,bool flag)=>flag?number:0;
            static T Pick<T>(T first,T second,bool left)=>left?first:second;
            static ref T Select<T>(ref T first,ref T second,bool left)=>ref(left?ref first:ref second);
            static ref readonly T Read<T>(in T item,int ignored)=>ref item;
            static int Borrow(in Leaf first,in Leaf second)=>first.Value*10+second.Value;
            static int Replace(ref Leaf value){value=new(){Value=9};return 0;}
            static int Consume(Leaf value)=>value.Value;
            static int ReadAndReplace(in Leaf first,int second)=>first.Value+second;
            static ReadOnlySpan<int> View(ReadOnlySpan<int> first,ReadOnlySpan<int> second,bool left)=>left?first:second;
            static void Put<T>(T value,out T output){output=value;}
            static int Position(int value,ref int trace){trace=trace*10+value;return value;}
        """+methods+"public static int Main(){"+body+"}}";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("in-position","return Digits(first:1,second:2,third:3);",123);
        yield return Case("reverse","return Digits(third:3,second:2,first:1);",123);
        yield return Case("mixed-in-position","return Digits(first:1,2,third:3);",123);
        yield return Case("position-then-reverse","return Digits(1,third:3,second:2);",123);
        yield return Case("source-order","int n=0;int x=Digits(third:Mark(ref n,1),first:Mark(ref n,2),second:Mark(ref n,3));return n==123?x:0;",231);
        yield return Case("value-snapshot","int n=4;return Digits(second:n,first:(n=7),third:n);",747);
        yield return Case("named-ref-order","int n=0;int x=Digits(third:Position(trace:ref n,value:1),first:Position(value:2,trace:ref n),second:Position(trace:ref n,value:3));return n==123?x:0;",231);
        yield return Case("heterogeneous","return Mixed(flag:true,number:7);",7);
        yield return Case("generic-inferred","return Pick(second:(byte)9,left:true,first:(byte)7);",7);
        yield return Case("generic-explicit","return Pick<char>(left:false,second:(char)65535,first:'x')==(char)65535?7:0;",7);
        yield return Case("generic-distinct-types","return Pair(second:true,first:7);",7,methods:"static A Pair<A,B>(A first,B second)=>first;");
        yield return Case("generic-typed-default","return Pick(second:7,first:default,left:true);",0);
        yield return Case("generic-target-new","return Pick(left:true,first:new(),second:new Leaf(){Value=7}).Value;",0,2);
        yield return Case("generic-forward","return Forward(7,3);",7,methods:"static T Forward<T>(T first,T second)=>Pick(left:true,second:second,first:first);");
        yield return Case("instance","Ops o=new();int x=o.Adjust(second:3,first:7);return o.Bias==1?x:0;",73);
        yield return Case("receiver-first-once","Ops[] a={new()};int n=0;int x=a[Index(ref n)].Adjust(second:Mark(ref n,2),first:Mark(ref n,3));return n==123&&a[0].Bias==1?x:0;",32,1);
        yield return Case("instance-generic","Ops o=new();return o.Pick(left:true,second:3,first:7);",7);
        yield return Case("implicit-this","Ops o=new();return o.Forward(7,3);",7);
        yield return Case("generic-owner","Holder<int> o=new(){Value=3};return o.Pick(second:(byte)9,first:(byte)7,left:true);",7);
        yield return Case("owned-transfer","Leaf a=new(){Value=7},b=new(){Value=3};Leaf c=Pick(second:b,left:true,first:a);return c.Value;",7,2);
        yield return Case("owned-borrow","Leaf a=new(){Value=7},b=new(){Value=3};return Borrow(second:in b,first:in a);",73,2);
        yield return Case("ref-return","int a=3,b=5;ref int r=ref Select(left:false,second:ref b,first:ref a);r=7;return b;",7);
        yield return Case("readonly-return","Leaf a=new(){Value=7};ref readonly Leaf r=ref Read(ignored:0,item:in a);return r.Value;",7,1);
        yield return Case("view-return","int[] a={3},b={7};ReadOnlySpan<int> x=View(left:false,second:b,first:a);return x[0];",7,2);
        yield return Case("view-forward","int[] a={3},b={7};return ForwardView(a,b)[0];",7,2,methods:"static ReadOnlySpan<int> ForwardView(ReadOnlySpan<int> a,ReadOnlySpan<int> b)=>View(second:b,left:false,first:a);");
        yield return Case("out-declaration","Put(output:out int result,value:7);return result;",7);
        yield return Case("out-inferred","Put(output:out var result,value:7);return result;",7);
        yield return Case("out-owned-discard","Put(output:out _,value:new Leaf(){Value=7});return 7;",7,1);
        yield return Case("escaped-name","return Escaped(@event:7,@class:3);",73,methods:"static int Escaped(int @event,int @class)=>@event*10+@class;");
        yield return Case("interface-contract-names","Mapper m=new();return Apply(m);",7,types:"public interface IMap{int Map(int contractFirst,int contractSecond);}public readonly struct Mapper:IMap{public int Map(int actualFirst,int actualSecond)=>actualFirst*10+actualSecond;}",methods:"static int Apply<T>(T mapper) where T:IMap=>mapper.Map(contractSecond:7,contractFirst:0);");
        yield return Case("direct-implementation-names","Mapper m=new();return m.Map(actualSecond:7,actualFirst:0);",7,types:"public interface IMap{int Map(int contractFirst,int contractSecond);}public readonly struct Mapper:IMap{public int Map(int actualFirst,int actualSecond)=>actualFirst*10+actualSecond;}");
        yield return Case("ref-struct","int[] a={7};Reader r=new(a);return r.Read(ignored:0,index:0);",7,1,types:"public readonly ref struct Reader{private readonly ReadOnlySpan<int> data;public Reader(ReadOnlySpan<int> value){data=value;}public int Read(int index,int ignored)=>data[index];}");
        yield return Case("owned-early-return","return Early(third:new Leaf(){Value=3},first:new Leaf(){Value=7},second:new Leaf(){Value=2});",7,3,methods:"static int Early(Leaf first,Leaf second,Leaf third){if(first.Value==7)return first.Value;return third.Value;}");
        foreach(var order in new[]{new[]{0,1,2},new[]{0,2,1},new[]{1,0,2},new[]{1,2,0},new[]{2,0,1},new[]{2,1,0}})
        {
            string[] names=["first","second","third"];int[] digits=new int[3];
            for(int i=0;i<3;i++)digits[order[i]]=i+1;
            var args=string.Join(",",order.Select((p,i)=>$"{names[p]}:Mark(ref n,{i+1})"));
            yield return Case("permutation-"+string.Join("",order),"int n=0;int x=Digits("+args+");return n==123?x:0;",digits[0]*100+digits[1]*10+digits[2]);
        }
    }

    private static object[] Case(string name,string body,int expected,int allocations=0,string methods="",string types="")=>[name,Source(body,methods,types),expected,allocations];

    [Theory] [MemberData(nameof(Values))]
    public void Source_order_values_and_resources_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name;Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_values_match(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("return Digits(First:1,second:2,third:3);","SHP3049")]
    [InlineData("return Digits(first:1,first:2,third:3);","SHP3049")]
    [InlineData("return Digits(1,first:2,third:3);","SHP3049")]
    [InlineData("return Digits(second:2,1,third:3);","SHP3049")]
    [InlineData("return Digits(second:2,first:1,3);","SHP3049")]
    [InlineData("return Digits(first:1,second:2);","SHP1004")]
    [InlineData("return Digits(first:1,second:2,third:3,fourth:4);","SHP1004")]
    [InlineData("return Mixed(flag:7,number:true);","SHP1004")]
    [InlineData("int a=1,b=2;return Select(first:in a,second:ref b,left:true);","SHP1004")]
    [InlineData("Ops o=new();return o.Adjust(@this:1,second:2);","SHP3049")]
    [InlineData("return Ops.Adjust(second:3,first:7);","SHP1004")]
    [InlineData("return Ops.Adjust(first:7,second:3);","SHP1004")]
    [InlineData("return Ops.Pick(left:true,second:3,first:7);","SHP1004")]
    [InlineData("return Ops.Pick<int>(left:true,second:3,first:7);","SHP1004")]
    [InlineData("return Pick(first:1,second:true,left:true);","SHP3038")]
    [InlineData("Leaf a=new(){Value=7};Leaf b=Pick(second:new Leaf(),first:a,left:true);return a.Value;","OWN2001")]
    [InlineData("Leaf a=new();return ReadAndReplace(first:in a,second:Replace(ref a));","OWN2002")]
    [InlineData("Leaf a=new();return ReadAndReplace(first:in a,second:Consume(a));","OWN2002")]
    [InlineData("Leaf a=new();return ReadAndReplace(second:Consume(a),first:in a);","OWN2001")]
    [InlineData("int a=3;ref int r=ref Select(second:ref a,first:ref a,left:true);return r;","OWN2002")]
    [InlineData("int[] a={3},b={7};ReadOnlySpan<int> x=View(second:b,first:a,left:false);b=new int[]{9};return x[0];","OWN2002")]
    [InlineData("int[] a={3},b={7};ReadOnlySpan<int> x=View(second:b,first:a,left:false);a=new int[]{9};return x[0];","OWN2002")]
    [InlineData("int a;return Digits(second:a,first:(a=7),third:3);","SHP2001")]
    public void Invalid_mapping_types_and_lifetimes_are_rejected(string body,string code)
    {
        var c=FrontendTests.Compile(Source(body));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Fact]
    public void Lowering_evaluates_source_order_and_passes_formal_parameter_order()
    {
        var c=FrontendTests.Compile(Source("return Digits(third:C(),first:A(),second:B());","static int A()=>1;static int B()=>2;static int C()=>3;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var calls=c.Lir!.Functions.Single(f=>f.Symbol.Name=="Main").Blocks.SelectMany(b=>b.Instructions).OfType<LirCall>().ToArray();
        Assert.Equal(["C","A","B","Digits"],calls.Select(x=>x.Function.Name));
        Assert.Equal([calls[1].Target,calls[2].Target,calls[0].Target],calls[3].Arguments.Select(x=>x.Value!.Value.Slot));
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Leaf x=Pick(second:new Leaf(){Value=3},first:new Leaf(){Value=7},left:true);return x.Value;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("return Sum(third:new Leaf(){Value=3},first:new Leaf(){Value=7},second:new Leaf(){Value=2});","static int Sum(Leaf first,Leaf second,Leaf third)=>first.Value+second.Value+third.Value;"),["a1:4","a2:4","a3:4","d1","d3","d2"]);
        yield return (Source("return Early(third:new Leaf(){Value=3},first:new Leaf(){Value=7},second:new Leaf(){Value=2});","static int Early(Leaf first,Leaf second,Leaf third){if(first.Value==7)return first.Value;return third.Value;}"),["a1:4","a2:4","a3:4","d1","d3","d2"]);
        yield return (Source("Put(output:out _,value:new Leaf(){Value=7});return 7;"),["a1:4","d1"]);
        yield return (Source("Leaf a=new(){Value=7},b=new(){Value=3};return Borrow(second:in b,first:in a);"),["a1:4","a2:4","d2","d1"]);
    }
}
