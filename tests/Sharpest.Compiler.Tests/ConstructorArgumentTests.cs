using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ConstructorArgumentTests
{
    internal static string Source(string body,string types="",string methods="")=>"""
        using System;
        enum Mode:byte{Zero,Seven=7}
        class Leaf{public int Value;}
        struct Triple{
            public int First;public int Second;public int Third;
            public Triple(int first,int second=2,int third=3){First=first;Second=second;Third=third;}
            public readonly int Code=>First*100+Second*10+Third;
        }
        struct Defaults{
            public int Value;
            public Defaults(int n=7){Value=n;}
        }
        struct Box<T> where T:unmanaged{
            public T Value;public int Tag;
            public Box(T value,T fallback=default(T),bool take=true,int tag=7){Value=take?value:fallback;Tag=tag;}
        }
        struct Owner{
            public Leaf Item;
            public Owner(Leaf value,int tag=7){Item=value;}
        }
        struct Owners{
            public Leaf First;public Leaf Second;
            public Owners(Leaf first,Leaf second,int tag=7){First=first;Second=second;}
        }
        readonly ref struct Reader{
            public ReadOnlySpan<int> Data{get;}public int Tag{get;}
            public Reader(ReadOnlySpan<int> data,int tag=7){Data=data;Tag=tag;}
        }
        """+types+"static class Program{"+"""
            static int Mark(ref int trace,int n){trace=trace*10+n;return n;}
            static int Consume(int[] values)=>values.Length;
        """+methods+"public static int Main(){"+body+"}}";

    private static object[] Case(string name,string body,int expected,int allocations=0,string types="",string methods="")=>[name,Source(body,types,methods),expected,allocations];
    public static IEnumerable<object[]> Values()
    {
        yield return Case("named","Triple value=new(third:3,first:1,second:2);return value.Code;",123);
        yield return Case("in-position","Triple value=new(first:7,9);return value.Code;",793);
        yield return Case("trailing","Triple value=new(7);return value.Code;",723);
        yield return Case("gap","Triple value=new(third:9,first:7);return value.Code;",729);
        yield return Case("source-order","int n=0;Triple value=new(third:Mark(ref n,1),first:Mark(ref n,2));return n==12?value.Code:0;",221);
        yield return Case("snapshot","int n=4;Triple value=new(third:n,first:(n=7));return value.Code;",724);
        yield return Case("initializer-order","int n=0;Triple value=new(third:Mark(ref n,1),first:Mark(ref n,2)){First=Mark(ref n,3)};return n==123?value.Code:0;",321);
        yield return Case("nested","Triple value=new(third:new Triple(first:3).Code,first:1);return value.Code;",443);
        yield return Case("zero-argument-default","Defaults value=new();return value.Value;",0);
        yield return Case("explicit-optional","Defaults value=new(n:7);return value.Value;",7);
        yield return Case("default-expression","Defaults value=default(Defaults);return value.Value;",0);
        yield return Case("array-default","Defaults[] values=new Defaults[1];return values[0].Value;",0,1);
        yield return Case("default-initializer","Defaults value=new(){Value=7};return value.Value;",7);
        yield return Case("parameterless-user","Stamp value=new();return value.Value;",7,types:"readonly struct Stamp{public int Value{get;}public Stamp(){Value=7;}}");
        yield return Case("parameterless-default","Stamp value=default;return value.Value;",0,types:"readonly struct Stamp{public int Value{get;}public Stamp(){Value=7;}}");
        yield return Case("generic-int","Box<int> value=new(tag:3,value:7);return value.Value+value.Tag;",10);
        yield return Case("generic-default","Box<int> value=new(take:false,value:9);return value.Value+value.Tag;",7);
        yield return Case("generic-char","Box<char> value=new(value:'x',take:false);return value.Value=='\0'?value.Tag:0;",7);
        yield return Case("generic-forward","Box<int> value=Build(9);return value.Value+value.Tag;",7,methods:"static Box<T> Build<T>(T value) where T:unmanaged=>new(take:false,value:value);");
        yield return Case("generic-nested","Box<Box<int>> value=new(value:new(value:7));return value.Value.Value;",7);
        yield return Case("target-new","Owner value=new(value:new(){Value=7});return value.Item.Value;",7,1);
        yield return Case("owned-order","Owners value=new(second:new(){Value=3},first:new(){Value=7});return value.First.Value;",7,2);
        yield return Case("owned-early-return","Owner value=new(value:new(){Value=7});if(value.Item.Value==7)return 7;return 0;",7,1);
        yield return Case("readonly-view","int[] a={7};Reader value=new(tag:3,data:a);return value.Data[0]+value.Tag;",10,1);
        yield return Case("view-optional","int[] a={7};Reader value=new(data:a);return value.Data[0]==value.Tag?7:0;",7,1);
        yield return Case("view-last-use","int[] a={7};Reader value=new(data:a);int n=value.Data[0];a=new int[]{9};return n;",7,2);
        yield return Case("view-forward","int[] a={7};Reader value=Read(a);return value.Data[0];",7,1,methods:"static Reader Read(ReadOnlySpan<int> a)=>new(data:a);");
        yield return Case("enum-default","Choice value=new(n:1);return value.Value;",7,types:"struct Choice{public int Value;public Choice(int n,Mode mode=Mode.Seven){Value=mode==Mode.Seven?7:0;}}");
        yield return Case("scalar-defaults","Scalars value=new(n:7);return value.Value;",7,types:"struct Scalars{public int Value;public Scalars(int n,byte b=7,char c='x',bool take=true){Value=take&&c=='x'&&b==7?n:0;}}");
        yield return Case("nullable-default","Maybe value=new(n:7);return value.Value;",7,types:"struct Maybe{public int Value;public Maybe(int n,int? other=null){Value=other.HasValue?other.Value:n;}}");
        yield return Case("string-default","Message value=new(n:7);return value.Text==\"seven\"?value.Value:0;",7,types:"struct Message{public int Value;public string Text;public Message(int n,string text=\"seven\"){Value=n;Text=text;}}");
        yield return Case("declaration-environment","int Token=9;Choice value=new(n:1);return Token==9?value.Value:0;",7,types:"struct Choice{private enum Token{Seven=7}public int Value;public Choice(int n,int v=(int)Token.Seven){Value=v;}}");
        yield return Case("escaped-name","Escaped value=new(@event:7);return value.Value;",7,types:"struct Escaped{public int Value;public Escaped(int @event,int @class=3){Value=@event;}}");
        yield return Case("private-default-bypass","Hidden value=new();return value.Value;",0,types:"struct Hidden{public int Value;private Hidden(int n=7){Value=n;}}");
        yield return Case("formerly-rejected-declaration","return 7;",7,types:"struct R{public R(int n=7){}}");
        yield return Case("formerly-rejected-names","Position a=new(offset:1,recordIndex:2,lineNumber:4);return a.Sum;",7,types:"readonly struct Position{public int Sum{get;}public Position(int offset,int recordIndex,int lineNumber){Sum=offset+recordIndex+lineNumber;}}");
        foreach(var order in new[]{new[]{0,1,2},new[]{0,2,1},new[]{1,0,2},new[]{1,2,0},new[]{2,0,1},new[]{2,1,0}})
        {
            string[] names=["first","second","third"];int[] digits=new int[3];
            for(int i=0;i<3;i++)digits[order[i]]=i+1;
            var args=string.Join(",",order.Select((p,i)=>$"{names[p]}:Mark(ref n,{i+1})"));
            yield return Case("permutation-"+string.Join("",order),"int n=0;Triple value=new("+args+");return n==123?value.Code:0;",digits[0]*100+digits[1]*10+digits[2]);
        }
    }

    [Theory] [MemberData(nameof(Values))]
    public void Constructors_match_csharp_values_and_reference_resources(string name,string source,int expected,int allocations)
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
    [InlineData("Triple value=new(third:3);return 0;","","SHP1004")]
    [InlineData("Triple value=new(1,2,3,4);return 0;","","SHP1004")]
    [InlineData("Triple value=new(first:1,first:2);return 0;","","SHP3049")]
    [InlineData("Triple value=new(First:1);return 0;","","SHP3049")]
    [InlineData("Triple value=new(third:1,2);return 0;","","SHP3049")]
    [InlineData("Triple value=new(first:1,second:true);return 0;","","SHP1004")]
    [InlineData("int n=1;Triple value=new(first:ref n);return 0;","","SHP1004")]
    [InlineData("return 0;","struct R{public R(int n=7,int other){}}","SHP3050")]
    [InlineData("return 0;","struct R{public R(int n=Read()){}static int Read()=>7;}","SHP3032")]
    [InlineData("return 0;","struct R{public R(int n=true){}}","SHP1004")]
    [InlineData("return 0;","struct R{public R(byte n=256){}}","SHP1004")]
    [InlineData("return 0;","struct R{public R(int n=int.MaxValue+1){}}","SHP3032")]
    [InlineData("return 0;","struct R{public R(Leaf n=default){}}","SHP3005")]
    [InlineData("return 0;","struct R{public R(ReadOnlySpan<int> n=default){}}","SHP3005")]
    [InlineData("return 0;","struct R<T>{public R(T n=default){}}","SHP3005")]
    [InlineData("return 0;","struct R<T> where T:struct{public R(T n=default){}}","SHP3005")]
    [InlineData("return 0;","struct R{public R(string n=null){}}","SHP1004")]
    [InlineData("return 0;","struct R{public R(int n=new int()){}}","SHP3032")]
    [InlineData("return 0;","struct R{public R(ref int n=7){}}","SHP3050")]
    [InlineData("return 0;","struct R{public R(params int[] n){}}","SHP0002")]
    [InlineData("return 0;","struct R{public R(int n,int n){}}","SHP1003")]
    [InlineData("R value=new(n:7);return 0;","struct R{private R(int n=7){}}","SHP1006")]
    [InlineData("int n;Triple value=new(third:n,first:(n=7));return 0;","","SHP2001")]
    [InlineData("Leaf a=new();Owners value=new(second:a,first:a);return 0;","","OWN2001")]
    [InlineData("Leaf a=new();Owner value=new(value:a);return a.Value;","","OWN2001")]
    [InlineData("int[] a={7};Reader value=new(data:a,tag:Consume(a));return value.Tag;","","OWN2002")]
    [InlineData("int[] a={7};Reader value=new(tag:Consume(a),data:a);return value.Tag;","","OWN2001")]
    [InlineData("int[] a={7};Reader value=new(data:a);a=new int[]{9};return value.Data[0];","","OWN2002")]
    [InlineData("Reader value=new();return value.Tag;","","SHP3034")]
    [InlineData("Triple value=new(first:default(Leaf));return 0;","","SHP3005")]
    public void Invalid_calls_defaults_and_lifetimes_are_rejected(string body,string types,string code)
    {
        var c=FrontendTests.Compile(Source(body,types));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Fact]
    public void Lowering_preserves_source_order_and_formal_slots()
    {
        var c=FrontendTests.Compile(Source("Triple value=new(third:C(),first:A());return value.Code;",methods:"static int A()=>1;static int C()=>3;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var calls=c.Lir!.Functions.Single(f=>f.Symbol.Name=="Main").Blocks.SelectMany(b=>b.Instructions).OfType<LirCall>().ToArray();
        Assert.Equal(["C","A","<new>","<get_Code>"],calls.Select(x=>x.Function.Name));
        Assert.Equal(calls[1].Target,calls[2].Arguments[0].Value!.Value.Slot);
        Assert.Equal(calls[0].Target,calls[2].Arguments[2].Value!.Value.Slot);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Owner value=new(value:new(){Value=7});return value.Item.Value;"),["a1:4","d1"]);
        yield return (Source("Owners value=new(second:new(){Value=3},first:new(){Value=7});return value.First.Value;"),["a1:4","a2:4","d2","d1"]);
        yield return (Source("Owner value=new(value:new(){Value=7});if(value.Item.Value==7)return 7;return 0;"),["a1:4","d1"]);
        yield return (Source("int[] a={7};Reader value=new(data:a);int n=value.Data[0];a=new int[]{9};return n;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("Message value=new(n:7);return value.Text==\"seven\"?value.Value:0;","struct Message{public int Value;public string Text;public Message(int n,string text=\"seven\"){Value=n;Text=text;}}"),[]);
        yield return (Source("Message value=new(text:$\"{7}\",n:7);return value.Text==\"7\"?value.Value:0;","struct Message{public int Value;public string Text;public Message(int n,string text=\"seven\"){Value=n;Text=text;}}"),["a1:1","d1"]);
    }
}
