using Sharpest.Compiler;
using Sharpest.Ownership;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ClassConstructorTests
{
    internal static string Source(string types,string body,string methods="")=>"""
        using System;
        using System.Collections.Generic;
        class Leaf{public int Value;}
        struct Pair{public int Number;public Leaf Item;}
        """+types+"static class Program{"+"""
        static int Mark(ref int trace,int n){trace=trace*10+n;return n;}
        static int Read(in Leaf item)=>item.Value;
        static int Take(Leaf item)=>item.Value;
        """+methods+"public static int Main(){"+body+"}}";

    private static object[] Case(string name,string types,string body,int allocations=1)=>[name,Source(types,body),allocations];
    public static IEnumerable<object[]> Values()
    {
        yield return Case("parameterless","class C{public int Value;public C(){Value=7;}}","C c=new();return c.Value;");
        yield return Case("parameter","class C{public int Value;public C(int n){Value=n;}}","C c=new(7);return c.Value;");
        yield return Case("readonly","class C{readonly int value;public C(int n){value=n;}public int Read()=>value;}","C c=new(7);return c.Read();");
        yield return Case("shadow","class C{public int Value;public C(int Value){this.Value=Value;}}","C c=new(7);return c.Value;");
        yield return Case("expression-body","class C{public int Value;public C(int n)=>Value=n;}","return new C(7).Value;");
        yield return Case("default-scalar","class C{public int Value;public bool Flag;public C(int n){Value+=n;}}","C c=new(7);return !c.Flag?c.Value:0;");
        yield return Case("default-niche","class C{public bool? Flag;public C(){}}","C c=new();return c.Flag is null?7:0;");
        yield return Case("default-string","class C{public string Text;public C(){Text=Text+\"\";}}","C c=new();return c.Text==\"\"?7:0;");
        yield return Case("optional-zero","class C{public int Value;public C(int n=7){Value=n;}}","C c=new();return c.Value;");
        yield return Case("optional-initializer","class C{public int Value;public C(int n=3){Value=n;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("named-order","class C{public int Value;public C(int a,int b=2,int c=3){Value=a*100+b*10+c;}}","int trace=0;C c=new(c:Mark(ref trace,1),a:Mark(ref trace,2));return trace==12&&c.Value==221?7:0;");
        yield return Case("argument-snapshot","class C{public int Value;public C(int a,int b){Value=a*10+b;}}","int n=3;C c=new(b:n,a:(n=7));return c.Value==73?7:0;");
        yield return Case("private-zero","class C{public int Value;private C(){Value=7;}public static C Make()=>new();}","C c=C.Make();return c.Value;");
        yield return Case("private-optional","class C{public int Value;private C(int n=7){Value=n;}public static C Make()=>new();}","C c=C.Make();return c.Value;");
        yield return Case("internal","class C{public int Value;internal C(int n){Value=n;}}","C c=new(7);return c.Value;");
        yield return Case("owned-parameter","class C{public Leaf Item;public C(Leaf item){Item=item;}}","C c=new(new(){Value=7});return c.Item.Value;",2);
        yield return Case("owned-body","class C{public Leaf Item;public C(int n){Item=new(){Value=n};}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("readonly-owned","class C{readonly Leaf item;public C(int n){item=new(){Value=n};}public int Read()=>item.Value;}","C c=new(7);return c.Read();",2);
        yield return Case("owned-overwrite","class C{public Leaf Item;public C(int n){Item=new(){Value=1};Item=new(){Value=n};}}","C c=new(7);return c.Item.Value;",3);
        yield return Case("initializer-overwrite","class C{public Leaf Item;public C(int n){Item=new(){Value=n};}}","C c=new(1){Item=new(){Value=7}};return c.Item.Value;",3);
        yield return Case("partial-struct","class C{public Pair Value;public C(int n){Value.Item=new(){Value=n};Value.Number+=0;}}","C c=new(7);return c.Value.Item.Value+c.Value.Number;",2);
        yield return Case("partial-field-read","class C{public Leaf Item;public int Value;public C(int n){Value=n;Item=new(){Value=Value};}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("early-return","class C{public Leaf Item;public C(int n){if(n==7){Item=new(){Value=n};return;}Item=new(){Value=3};}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("other-branch","class C{public Leaf Item;public C(int n){if(n==7){Item=new(){Value=3};return;}Item=new(){Value=7};}}","C c=new(9);return c.Item.Value;",2);
        yield return Case("loop","class C{public Leaf Item;public C(int n){Item=new(){Value=1};for(int i=1;i<n;i++)Item.Value++;}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("restore-field","class C{public Leaf Item;public C(int n){Item=new(){Value=1};Leaf old=Item;Item=new(){Value=n};}}","C c=new(7);return c.Item.Value;",3);
        yield return Case("restore-struct","class C{public Pair Value;public C(int n){Value.Item=new(){Value=1};Pair old=Value;Value=new(){Item=new(){Value=n}};}}","C c=new(7);return c.Value.Item.Value;",3);
        yield return Case("complete-method","class C{public Leaf Item;public C(int n){Item=new(){Value=n-1};Increment();}void Increment(){Item.Value++;}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("complete-getter","class C{public Leaf Item;public int Value;public C(int n){Item=new(){Value=n};int value=Read;Value=value;}int Read=>Item.Value;}","C c=new(7);return c.Value;",2);
        yield return Case("borrow-field","class C{public Leaf Item;public C(int n){Item=new(){Value=n};ref int x=ref Item.Value;x=7;}}","C c=new(1);return c.Item.Value;",2);
        yield return Case("array-field","class C{public int[] Items;public C(int n){Items=new int[]{n};}}","C c=new(7);return c.Items[0];",2);
        yield return Case("list-field","class C{public List<int> Items;public C(int n){Items=new(1);Items.Add(n);}}","C c=new(7);return c.Items[0];",2);
        yield return Case("generic-value","class C<T> where T:unmanaged{public T Value;public C(T value=default(T)){Value=value;}}","C<int> c=new(7);C<int> d=new();return c.Value+d.Value;",2);
        yield return Case("generic-owner","class C<T>{public T Value;public C(T value){Value=value;}}","C<Leaf> c=new(new(){Value=7});return c.Value.Value;",2);
        yield return Case("generic-private","class C<T>{public T Value;private C(T value){Value=value;}public static C<T> Make(T value)=>new(value);}","C<Leaf> c=C<Leaf>.Make(new(){Value=7});return c.Value.Value;",2);
        yield return Case("generic-method","class C{public int Value;public C(int n){Value=Echo(n);}static T Echo<T>(T value)=>value;}","C c=new(7);return c.Value;");
        yield return Case("construction-order","class C{public int Value;public C(Span<int> order,int n){order[0]=order[0]*10+2;Value=n;}}","int[] order={1};int trace=0;C c=new(order,Mark(ref trace,1)){Value=order[0]=order[0]*10+3};return trace==1&&order[0]==123&&c.Value==123?7:0;",2);
        yield return Case("move-result","class C{public int Value;public C(int n){Value=n;}}","C c=new(7);C d=c;return d.Value;");
        yield return Case("replace-result","class C{public int Value;public C(int n){Value=n;}}","C c=new(1);c=new(c.Value+6);return c.Value;",2);
        yield return Case("construction-loop","class C{public Leaf Item;public C(int n){Item=new(){Value=n};}}","int sum=0;for(int i=0;i<3;i++){C c=new(7);sum+=c.Item.Value;}return sum==21?7:0;",6);
        yield return Case("empty","class C{public C(){}}","C c=new();return 7;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name,string source,int allocations)
    {
        _=name;Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name,string source,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    public static IEnumerable<object[]> Invalid()
    {
        string[] bodies=[
            "", "if(n==7)return;Item=new();", "if(n==7)Item=new();", "while(n>0){Item=new();n--;}",
            "Value=Item.Value;Item=new();", "Item.Value=7;", "Read();Item=new();", "Value=Code;Item=new();",
            "C other=this;Item=new();", "Accept(this);Item=new();", "Borrow(in this);Item=new();",
            "ref readonly C other=ref this;Item=new();", "Item=new();Leaf moved=Item;", "Item=new();if(n>0){Leaf moved=Item;}",
            "Item=new();Accept(this);", "this=new C(7);", "Replace(ref this);Item=new();", "Output(out this);Item=new();"
        ];
        for(int i=0;i<bodies.Length;i++)
            yield return ["body-"+i,Source("class C{public Leaf Item;public int Value;public C(int n){"+bodies[i]+"}"+
                "int Read()=>Item.Value;int Code=>Item.Value;static void Accept(C c){}static void Borrow(in C c){}"+
                "static void Replace(ref C c){}static void Output(out C c){c=new(1);}}","return 0;")];
        yield return ["missing-struct-leaf",Source("class C{public Pair Value;public C(){Value.Number=7;}}","return 0;")];
        yield return ["initializer-cannot-repair",Source("class C{public Leaf Item;public C(){}}","C c=new(){Item=new()};return 0;")];
        yield return ["missing-argument",Source("class C{public C(int n){}}","C c=new();return 0;")];
        yield return ["private-zero",Source("class C{private C(){}}","C c=new();return 0;")];
        yield return ["private-optional",Source("class C{private C(int n=7){}}","C c=new();return 0;")];
        yield return ["private-required",Source("class C{private C(int n){}}","C c=new(n:7);return 0;")];
        yield return ["duplicate-constructor",Source("class C{public C(int n){}public C(int other){}}","return 0;")];
        yield return ["chain",Source("class C{public C():base(){}}","return 0;")];
        yield return ["static",Source("class C{static C(){}}","return 0;")];
        yield return ["readonly-initializer",Source("class C{public readonly int Value;public C(){Value=1;}}","C c=new(){Value=7};return 0;")];
        yield return ["readonly-other",Source("class C{public readonly int Value;public C(C other){other.Value=7;Value=1;}}","return 0;")];
        yield return ["readonly-after",Source("class C{public readonly int Value;public C(){Value=1;}}","C c=new();c.Value=7;return 0;")];
        yield return ["owned-twice",Source("class C{public Leaf Item;public C(Leaf value){Item=value;Leaf other=value;}}","return 0;")];
        yield return ["generic-unassigned",Source("class C<T>{public T Value;public C(){}}","return 0;")];
        yield return ["generic-read",Source("class C<T>{public T Value;public C(T value){T other=Value;Value=value;}}","return 0;")];
        yield return ["duplicate-name",Source("class C{public C(int n,int m){}}","C c=new(n:1,n:2);return 0;")];
        yield return ["bad-default-unused",Source("class C{public C(int n=Missing){}}","return 0;")];
    }

    [Theory] [MemberData(nameof(Invalid))]
    public void Invalid_construction_is_rejected_even_when_unused(string name,string source)
    {
        _=name;var c=FrontendTests.Compile(source);Assert.False(c.Success);
        Assert.NotEmpty(c.Diagnostics);Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Fact]
    public void Handle_allocation_does_not_initialize_the_payload_in_ownership_ir()
    {
        var result=OwnershipChecker.Check(new([new("this",[new("",true),new("0"),new("1",true)])],
            [new(0,[new Allocate("this","C",HandleOnly:true),new ReadOwner("this","partial"),
                new InitializeField("this","0"),new ReadOwner("this","field","0"),
                new ReadOwner("this","still-partial"),new InitializeField("this","1"),
                new ReadOwner("this","complete")],new OwnershipReturn())]));
        Assert.Equal(new[]{"partial","still-partial"},result.Diagnostics.Select(d=>d.Site));
    }

    [Fact]
    public void Missing_payload_is_rejected_by_both_definite_assignment_and_ownership()
    {
        var c=FrontendTests.Compile(Source("class C{public Leaf Item;public C(){}}","return 0;"));
        Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code=="SHP2001");
        Assert.Contains(c.Diagnostics,d=>d.Code=="OWN2001");
    }

    [Fact]
    public void Receiver_is_allocated_once_and_keeps_the_ordinary_class_layout()
    {
        var c=FrontendTests.Compile(Source("class C{public Leaf Item;public int Value;public C(int n){Item=new(){Value=n};Value=n;}}",
            "C c=new(7);return c.Value;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var constructor=Assert.Single(c.Lir!.Functions,f=>f.Symbol.Name=="<new>");
        var allocation=Assert.Single(constructor.Blocks.SelectMany(b=>b.Instructions).OfType<LirAllocate>(),a=>a.Target.IsConstructingObject);
        Assert.True(allocation.Target.IsConstructingObject);
        Assert.Equal(8,TargetLayout.Get(allocation.Target.Type).Size);
        Assert.Equal(16,TargetLayout.GetObjectPayload(allocation.ObjectType).Size);
        Assert.Equal(2,allocation.ObjectType.Fields.Count);
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("class C{public Leaf Item;public C(Leaf value){Item=value;}}",
            "C c=new(new(){Value=7});return c.Item.Value;"),["a1:4","a2:8","d1","d2"]);
        yield return (Source("class C{public Leaf Item;public C(int n){Item=new(){Value=n};}}",
            "C c=new(7);return c.Item.Value;"),["a1:8","a2:4","d2","d1"]);
        yield return (Source("class C{public Leaf Item;public C(int n){Item=new(){Value=n};}}",
            "C c=new(1){Item=new(){Value=7}};return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("class C{public Leaf Item;public C(int n){Item=new(){Value=1};Leaf old=Item;Item=new(){Value=n};}}",
            "C c=new(7);return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("class C<T>{public T Value;public C(T value){Value=value;}}",
            "C<Leaf> c=new(new(){Value=7});return c.Value.Value;"),["a1:4","a2:8","d1","d2"]);
    }
}
