using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OptionalArgumentTests
{
    internal static string Source(string body,string methods="",string types="")=>"""
        using System;
        enum Mode:byte { Zero,Seven=7 }
        public class Leaf {public int Value;}
        public struct Pair {public int X;public int Y;}
        public struct Ops {
            public int Bias;
            public int Adjust(int first=7,int second=3){Bias++;return first*10+second;}
            public readonly T Pick<T>(T value,bool take=true,T fallback=default) where T:unmanaged=>take?value:fallback;
            public int Forward()=>Adjust(second:9);
        }
        public struct Holder<T> where T:unmanaged {
            public T Value;
            public readonly T Read(T fallback=default(T))=>fallback;
            public readonly U Pick<U>(U value,bool take=true,U fallback=default(U)) where U:unmanaged=>take?value:fallback;
        }
        """+types+"static class Program {"+"""
            static int Digits(int first=1,int second=2,int third=3)=>first*100+second*10+third;
            static int Mark(ref int trace,int digit){trace=trace*10+digit;return digit;}
            static int Index(ref int trace){trace=trace*10+1;return 0;}
            static T Pick<T>(T value,bool take=true,T fallback=default(T)) where T:unmanaged=>take?value:fallback;
        """+methods+"public static int Main(){"+body+"}}";

    public static IEnumerable<object[]> Values()
    {
        yield return Case("all","return Digits();",123);
        yield return Case("trailing","return Digits(7);",723);
        yield return Case("two","return Digits(7,9);",793);
        yield return Case("gap","return Digits(third:7);",127);
        yield return Case("gap-reverse","return Digits(third:7,first:9);",927);
        yield return Case("in-position","return Digits(first:7,9);",793);
        yield return Case("source-order","int n=0;int x=Digits(third:Mark(ref n,1),first:Mark(ref n,2));return n==12?x:0;",221);
        yield return Case("snapshot","int n=4;return Digits(third:n,first:(n=7));",724);
        yield return Case("required","return Required(7);",73,methods:"static int Required(int first,int second=3)=>first*10+second;");
        yield return Case("required-gap","return Required(last:9,first:7);",739,methods:"static int Required(int first,int middle=3,int last=4)=>first*100+middle*10+last;");
        yield return Case("instance","Ops o=new();int x=o.Adjust();return o.Bias==1?x:0;",73);
        yield return Case("receiver-first-once","Ops[] a={new()};int n=0;int x=a[Index(ref n)].Adjust(second:Mark(ref n,2));return n==12&&a[0].Bias==1?x:0;",72,1);
        yield return Case("implicit-this","Ops o=new();return o.Forward();",79);
        yield return Case("generic-inferred","return Pick((byte)7);",7);
        yield return Case("generic-explicit","return Pick<char>('x',take:false);",0);
        yield return Case("generic-omitted-only","return Zero<int>();",0,methods:"static T Zero<T>(T value=default) where T:unmanaged=>value;");
        yield return Case("generic-forward","return Forward(7);",7,methods:"static T Forward<T>(T value) where T:unmanaged=>Pick(value);");
        yield return Case("generic-forward-default","return Forward<int>();",0,methods:"static T Forward<T>(T value=default(T)) where T:unmanaged=>Pick(value,take:false);");
        yield return Case("instance-generic","Ops o=new();return o.Pick(7);",7);
        yield return Case("generic-owner","Holder<int> o=new();return o.Read();",0);
        yield return Case("generic-owner-method","Holder<int> o=new();return o.Pick((byte)7);",7);
        yield return Case("nested-generic-owner","return Forward<int>();",0,methods:"static T Forward<T>() where T:unmanaged{Holder<T> h=new();return h.Read();}");
        yield return Case("scalars","return Read();",7,methods:"static int Read(byte n=1+6,char c='x',bool enabled=true)=>c=='x'&&enabled?n:0;");
        yield return Case("enum","return Read();",7,methods:"static int Read(Mode m=Mode.Seven)=>m==Mode.Seven?7:0;");
        yield return Case("enum-zero","return Read();",7,methods:"static int Read(Mode m=0)=>m==Mode.Zero?7:0;");
        yield return Case("unchecked","return Read();",7,methods:"static int Read(int n=unchecked(int.MaxValue+1))=>n==int.MinValue?7:0;");
        yield return Case("copy-default","return Read();",7,methods:"static int Read(Pair p=default)=>p.X==0&&p.Y==0?7:0;");
        yield return Case("string-literal","return Read();",7,methods:"static int Read(string s=\"seven\")=>s==\"seven\"?7:0;");
        yield return Case("string-repeat","return Read()+Read();",14,methods:"static int Read(string s=\"seven\")=>s==\"seven\"?7:0;");
        yield return Case("string-transfer","string s=Text();return s==\"seven\"?5:0;",5,methods:"static string Text(string value=\"seven\")=>value;");
        yield return Case("string-explicit-owned","return Read($\"{7}\");",1,1,methods:"static int Read(string s=\"seven\")=>s==\"7\"?1:0;");
        yield return Case("nullable-null","return Read();",7,methods:"static int Read(char? c=null)=>c.HasValue?0:7;");
        yield return Case("nullable-constant","return Read();",7,methods:"static int Read(byte? n=7)=>n.HasValue?n.Value:0;");
        yield return Case("nullable-owned-none","return Read();",7,methods:"static int Read(Leaf? item=null)=>item is null?7:0;");
        yield return Case("generic-nullable-none","return Read<int>();",7,methods:"static int Read<T>(T? item=null) where T:unmanaged=>item is null?7:0;");
        yield return Case("generic-nullable-forward","return Forward<int>();",7,methods:"static int Read<T>(T? item=null) where T:unmanaged=>item is null?7:0;static int Forward<T>() where T:unmanaged=>Read<T>();");
        yield return Case("in-temporary","return Read();",7,methods:"static int Read(in int n=7)=>n;");
        yield return Case("in-string","return Read();",5,methods:"static int Read(in string n=\"seven\")=>n==\"seven\"?5:0;");
        yield return Case("ref-out","int a=3;Put(ref a,out int b);return a+b;",14,methods:"static void Put(ref int a,out int b,int value=7){a=value;b=value;}");
        yield return Case("named-ref-out","int a=3;Put(b:out int b,a:ref a);return a+b;",14,methods:"static void Put(ref int a,out int b,int value=7){a=value;b=value;}");
        yield return Case("owned-transfer","return Read(new Leaf(){Value=7});",7,1,methods:"static int Read(Leaf item,int ignored=3)=>item.Value;");
        yield return Case("owned-source-order","return Read(second:new Leaf(){Value=3},first:new Leaf(){Value=7});",73,2,methods:"static int Read(Leaf first,Leaf second,int ignored=0)=>first.Value*10+second.Value;");
        yield return Case("declaration-environment","int Mode=3;return Read()+Mode;",10,methods:"static int Read(int n=(int)Mode.Seven)=>n;");
        yield return Case("private-declaration-enum","return Defaults.Read();",7,types:"public static class Defaults{private enum Token{Seven=7}public static int Read(int n=(int)Token.Seven)=>n;}");
        yield return Case("declaration-using","return Helpers.Defaults.Read();",7,types:"namespace Choices{public enum Token{Seven=7}}namespace Helpers{using Choices;public static class Defaults{public static int Read(int n=(int)Token.Seven)=>n;}}",methods:"static int Unused()=>0;");
        const string contract="public interface IMap{int Map(int contractFirst=7,int contractSecond=3);}public readonly struct Mapper:IMap{public int Map(int actualFirst=9,int actualSecond=8)=>actualFirst*10+actualSecond;}";
        yield return Case("interface-default","Mapper m=new();return Apply(m);",73,types:contract,methods:"static int Apply<T>(T mapper) where T:IMap=>mapper.Map();");
        yield return Case("interface-named-gap","Mapper m=new();return Apply(m);",72,types:contract,methods:"static int Apply<T>(T mapper) where T:IMap=>mapper.Map(contractSecond:2);");
        yield return Case("implementation-default","Mapper m=new();return m.Map();",98,types:contract);
        yield return Case("interface-required-implementation","Mapper m=new();return Apply(m);",73,types:"public interface IMap{int Map(int x=7,int y=3);}public readonly struct Mapper:IMap{public int Map(int a,int b)=>a*10+b;}",methods:"static int Apply<T>(T mapper) where T:IMap=>mapper.Map();");
        yield return Case("interface-forward","Mapper m=new();return Forward(m);",73,types:contract,methods:"static int Apply<T>(T mapper) where T:IMap=>mapper.Map();static int Forward<T>(T mapper) where T:IMap=>Apply(mapper);");
    }

    private static object[] Case(string name,string body,int expected,int allocations=0,string methods="",string types="")=>[name,Source(body,methods,types),expected,allocations];

    [Theory] [MemberData(nameof(Values))]
    public void Defaults_values_and_resources_match_csharp(string name,string source,int expected,int allocations)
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
    [InlineData("return Required();","static int Required(int x,int y=7)=>x+y;","SHP1004")]
    [InlineData("return Required(y:7);","static int Required(int x,int y=7)=>x+y;","SHP1004")]
    [InlineData("return Digits(first:1,first:2);","","SHP3049")]
    [InlineData("return Digits(First:1);","","SHP3049")]
    [InlineData("return Digits(third:1,2);","","SHP3049")]
    [InlineData("return Digits(1,2,3,4);","","SHP1004")]
    [InlineData("return Zero();","static T Zero<T>(T value=default) where T:unmanaged=>value;","SHP3038")]
    [InlineData("return 0;","static int Unused(ref int n=7)=>n;","SHP3050")]
    [InlineData("return 0;","static int Unused(out int n=7){n=7;return n;}","SHP3050")]
    [InlineData("return 0;","static int Unused(int x=7,int y)=>x+y;","SHP3050")]
    [InlineData("return 0;","static int Unused(int x=Getter())=>x;static int Getter()=>7;","SHP3032")]
    [InlineData("return 0;","static int Unused(byte x=256)=>x;","SHP1004")]
    [InlineData("return 0;","static int Unused(int x=true)=>x;","SHP1004")]
    [InlineData("return 0;","static int Unused(int x=int.MaxValue+1)=>x;","SHP3032")]
    [InlineData("return 0;","static int Unused(Leaf x=default)=>0;","SHP3005")]
    [InlineData("return 0;","static int Unused(string x=null)=>0;","SHP1004")]
    [InlineData("return 0;","static T Unused<T>(T x=default)=>x;","SHP3005")]
    [InlineData("return 0;","static int Unused(Span<int> x=default)=>0;","SHP3005")]
    [InlineData("return 0;","static int Unused(int x=new int())=>x;","SHP3032")]
    [InlineData("return 0;","static int Unused(params int[] x)=>0;","SHP0002")]
    [InlineData("ref readonly int n=ref Read();return n;","static ref readonly int Read(in int n=7)=>ref n;","SHP3010")]
    public void Invalid_calls_and_unused_declarations_are_rejected(string body,string methods,string code)
    {
        var c=FrontendTests.Compile(Source(body,methods));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("Leaf a=new();return Read(first:a,second:a);","static int Read(Leaf first,Leaf second,int n=0)=>n;","OWN2001")]
    [InlineData("Leaf a=new();return Read(first:in a,second:Consume(a));","static int Read(in Leaf first,int second,int n=0)=>n;static int Consume(Leaf a)=>0;","OWN2002")]
    [InlineData("int a;return Read(y:a,x:(a=7));","static int Read(int x=1,int y=2,int z=3)=>x+y+z;","SHP2001")]
    [InlineData("return Direct();","static int Direct(){Required m=new();return m.Read();}","SHP1004")]
    public void Omissions_preserve_ownership_assignment_and_concrete_required_parameters(string body,string methods,string code)
    {
        var types="public interface IRequired{int Read(int x=7);}public readonly struct Required:IRequired{public int Read(int y)=>y;}";
        var c=FrontendTests.Compile(Source(body,methods,types));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Resource_fixtures_match_reference_events()
    {
        foreach(var fixture in ResourceTraces())
        {
            var c=FrontendTests.Compile(fixture.Source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
            var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
            Assert.Equal(fixture.Events.Count(e=>e.StartsWith("a")),result.AllocationCount);
            Assert.Equal(result.AllocationCount,result.DropCount);
        }
    }

    [Fact]
    public void Optional_main_is_not_an_entry_point()
    {
        var c=FrontendTests.Compile("static class Program{static int Main(int n=0)=>n;}");
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP1001");
    }

    [Fact]
    public void Lowering_keeps_explicit_order_then_supplies_defaults_in_formal_slots()
    {
        var c=FrontendTests.Compile(Source("return Digits(third:C(),first:A());","static int A()=>1;static int C()=>3;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var calls=c.Lir!.Functions.Single(f=>f.Symbol.Name=="Main").Blocks.SelectMany(b=>b.Instructions).OfType<LirCall>().ToArray();
        Assert.Equal(["C","A","Digits"],calls.Select(x=>x.Function.Name));
        Assert.Equal(calls[1].Target,calls[2].Arguments[0].Value!.Value.Slot);
        Assert.Equal(calls[0].Target,calls[2].Arguments[2].Value!.Value.Slot);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("return Read();","static int Read(string text=\"seven\")=>7;"),[]);
        yield return (Source("return Read(second:new Leaf(){Value=3},first:new Leaf(){Value=7});","static int Read(Leaf first,Leaf second,int ignored=0)=>7;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("return Read(new Leaf(){Value=7});","static int Read(Leaf first,string second=\"seven\"){if(first.Value==7)return 7;return 0;}"),["a1:4","d1"]);
        yield return (Source("return Read($\"{7}\");","static int Read(string text=\"seven\",int n=7)=>n;"),["a1:1","d1"]);
    }
}
