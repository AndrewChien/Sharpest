using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class ClassAutoPropertyTests
{
    private const string ReadOnly="[Sharpest.CompilerServices.ReadOnlyReceiver]";
    private const string AttributeDefinition="namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    internal static string Source(string types,string body,string methods="")=>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Pair{public int Number;public Leaf Item;}"+
        types+"static class Program{static int Take(Leaf value)=>value.Value;static int Read(in Leaf value)=>value.Value;"+
        methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name,string types,string body,int allocations=1,string methods="")=>[name,Source(types,body,methods),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("implicit-default","class C{public int Value{get;}}","C c=new();return c.Value==0?7:0;");
        yield return Case("parameter","class C{public int Value{get;}public C(int n){Value=n;}}","C c=new(7);return c.Value;");
        yield return Case("shadow","class C{public int Value{get;}public C(int Value){this.Value=Value;}}","return new C(7).Value;");
        yield return Case("expression-body","class C{public int Value{get;}public C(int n)=>Value=n;}","return new C(7).Value;");
        yield return Case("private","class C{int value{get;}public C(int n){value=n;}public int Read()=>value;}","C c=new(7);return c.Read();");
        yield return Case("internal","class C{internal int Value{get;}internal C(int n){Value=n;}}","C c=new(7);return c.Value;");
        yield return Case("defaults","class C{public int Value{get;}public bool Flag{get;}public C(int n){Value+=n;}}","C c=new(7);return !c.Flag?c.Value:0;");
        yield return Case("niche","class C{public bool? Flag{get;}}","C c=new();return c.Flag is null?7:0;");
        yield return Case("string-default","class C{public string Text{get;}public C(){Text=Text+\"\";}}","C c=new();return c.Text==\"\"?7:0;");
        yield return Case("optional-named","class C{public int Value{get;}public C(int n=7,int other=0){Value=n+other;}}","C c=new(other:0);return c.Value;");
        yield return Case("compound","class C{public int Value{get;}public C(int n){Value=1;for(int i=1;i<n;i++)Value++;}}","C c=new(7);return c.Value;");
        yield return Case("branch-return","class C{public Leaf Item{get;}public C(int n){if(n==7){Item=new(){Value=n};return;}Item=new();}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("branch-fallthrough","class C{public Leaf Item{get;}public C(int n){if(n==0){Item=new();return;}Item=new(){Value=n};}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("partial-copy-read","class C{public int Value{get;}public Leaf Item{get;}public C(int n){Value=n;Item=new(){Value=Value};}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("partial-owned-read","class C{public Leaf Item{get;}public Leaf Other{get;}public C(int n){Item=new(){Value=n};Other=new(){Value=Item.Value};}}","C c=new(7);return c.Other.Value;",3);
        yield return Case("owned-argument","class C{public Leaf Item{get;}public C(Leaf item){Item=item;}}","C c=new(new(){Value=7});return Read(c.Item);",2);
        yield return Case("owned-overwrite","class C{public Leaf Item{get;}public C(int n){Item=new(){Value=1};Item=new(){Value=n};}}","C c=new(7);return c.Item.Value;",3);
        yield return Case("string-overwrite","class C{public string Text{get;}public C(int n){Text=$\"{1}\";Text=$\"{n}\";}}","C c=new(7);return c.Text==\"7\"?7:0;",3);
        yield return Case("owned-struct","class C{public Pair Value{get;}public C(int n){Value=new(){Item=new(){Value=n}};}}","C c=new(7);return c.Value.Item.Value+c.Value.Number;",2);
        yield return Case("array-view","class C{public int[] Items{get;}public C(int n){Items=new int[]{n};}}","C c=new(7);ReadOnlySpan<int> view=c.Items;return view[0];",2);
        yield return Case("list-read","class C{public List<int> Items{get;}public C(List<int> items){Items=items;}}","List<int> items=new(1);items.Add(7);C c=new(items);return c.Items[0];",2);
        yield return Case("generic-copy","class C<T> where T:unmanaged{public T Value{get;}public C(T value=default(T)){Value=value;}}","C<int> c=new(7);C<int> d=new();return c.Value+d.Value;",2);
        yield return Case("generic-owned","class C<T>{public T Value{get;}public C(T value){Value=value;}}","C<Leaf> c=new(new(){Value=7});return c.Value.Value;",2);
        yield return Case("copy-snapshot","struct S{public int N;}class C{public S Value{get;}public C(int n){Value=new(){N=n};}}","C c=new(7);S copy=c.Value;copy.N=0;return c.Value.N;");
        yield return Case("whole-move","class C{public Leaf Item{get;}public C(int n){Item=new(){Value=n};}}","C c=new(7);C moved=c;return moved.Item.Value;",2);
        yield return Case("last-use","class C{public int[] Items{get;}public C(int n){Items=new int[]{n};}}","C c=new(7);var view=Items(in c);int n=view[0];c=new(1);return n;",4,"static ReadOnlySpan<int> Items(in C c)=>c.Items;");
        yield return Case("temporary-read","class C{public int[] Items{get;}public C(int n){Items=new int[]{n};}}","return new C(7).Items[0];",2);
        yield return Case("complete-getter","class C{public Leaf Item{get;}public int Value{get;}public C(int n){Item=new(){Value=n};int code=Code;Value=code;}int Code=>Item.Value;}","C c=new(7);return c.Value;",2);
        yield return Case("interface-ref","interface I{int Value{get;}}class C:I{public int Value{get;}public C(int n){Value=n;}}","C c=new(7);return Get(ref c);",1,"static int Get<T>(ref T c) where T:class,I=>c.Value;");
        yield return Case("interface-in","interface I{"+ReadOnly+"int Value{get;}}class C:I{public int Value{get;}public C(int n){Value=n;}}","C c=new(7);return Get(in c);",1,"static int Get<T>(in T c) where T:class,I=>c.Value;");
        yield return Case("interface-generic","interface I<U>{U Value{get;}}class C<U>:I<U> where U:unmanaged{public U Value{get;}public C(U n){Value=n;}}","C<int> c=new(7);return Get<C<int>,int>(ref c);",1,"static U Get<T,U>(ref T c) where T:class,I<U> =>c.Value;");
        yield return Case("interface-inherited","interface I{int Value{get;}}interface J:I{}class C:J{public int Value{get;}public C(int n){Value=n;}}","C c=new(7);return Get(ref c);",1,"static int Get<T>(ref T c) where T:J=>c.Value;");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name,string source,int allocations)
    {
        _=name;Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source+AttributeDefinition));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
        Assert.DoesNotContain(c.Hir!.Functions,f=>f.Symbol.Id<0);Assert.DoesNotContain(c.Hir.Types,t=>t.IsInterface);
    }

    public static IEnumerable<object[]> Native()=>Values().SelectMany(c=>new[]{false,true}.Select(o=>c.Append((object)o).ToArray()));
    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name,string source,int allocations,bool optimize)
    {
        _=allocations;var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    public static IEnumerable<object[]> Invalid()
    {
        string[] declarations=[
            "class C{public int Value{get;set;}=true;}", "class C{public int Value{get;init;}=true;}",
            "class C{public int Value{get;}=true;}", "class C{public static int Value{get;}}",
            "static class C{public int Value{get;}}", "class C{public ref int Value{get;}}",
            "class C{public int Value{private get;}}", "class C{public int Value{[Unknown]get;}}",
            "class C{public ReadOnlySpan<int> Items{get;}}", "class C{public Span<int> Items{get;}}",
            "ref struct View{public ReadOnlySpan<int> Items;}class C{public View Value{get;}}",
            "class C{public int Value{get;}public int Value;}", "class C{public int Value{get;}public int Value()=>7;}",
            "class C{public int C{get;}}", "class C<T>{public T Value{get;}public C(){}}",
            "class C<T>{public T Value{get;}public C(T value){T copy=Value;Value=value;}}",
            "class C{public Leaf Item{get;}public C(){}}",
            "class C{public Leaf Item{get;}public C(int n){if(n==7)return;Item=new();}}",
            "class C{public Leaf Item{get;}public C(int n){if(n==7)Item=new();}}",
            "class C{public Leaf Item{get;}public C(int n){while(n>0){Item=new();n--;}}}",
            "class C{public Leaf Item{get;}public C(){int n=Item.Value;Item=new();}}",
            "class C{public Leaf Item{get;}public C(){Item=new();Leaf moved=Item;}}",
            "class C{public Leaf Item{get;}public C(){Item=new();Item.Value=7;}}",
            "class C{public int Value{get;}public C(C other){other.Value=7;}}",
            "class C{public int Value{get;}public void Change(){Value=7;}}",
            "class C{public Leaf Item{get;}public int Value{get;}public C(){Value=Code;Item=new();}int Code=>7;}",
            "class C{public Leaf Item{get;}public C(){Read();Item=new();}int Read()=>7;}",
            "interface I{Leaf Value{get;}}class C:I{public Leaf Value{get;}public C(){Value=new();}}",
            "interface I<T>{T Value{get;}}class C<T>:I<T>{public T Value{get;}public C(T n){Value=n;}}",
            "interface I{int Value{get;}}class C:I{internal int Value{get;}}",
            "interface I{int Value{get;}}class C:I{private int Value{get;}}",
            "interface I{int Value{get;}}class C:I{public int Value;}"
        ];
        for(int i=0;i<declarations.Length;i++)yield return ["declaration-"+i,Source(declarations[i],"return 0;")];
        const string types="class C{public int Value{get;}public Leaf Item{get;}public int[] Items{get;}public List<int> Values{get;}public C(int n=7){Value=n;Item=new(){Value=n};Items=new int[]{n};Values=new(1);}}";
        string[] bodies=[
            "C c=new();c.Value=8;", "C c=new();c.Value++;", "C c=new(){Value=8};",
            "C c=new();ref int x=ref c.Value;", "C c=new();ref readonly int x=ref c.Value;",
            "C c=new();Write(ref c.Value);", "C c=new();Out(out c.Value);", "C c=new();Borrow(in c.Value);",
            "C c=new();Read(in c.Item);", "C c=new();Leaf moved=c.Item;", "C c=new();Take(c.Item);", "C c=new();c.Item.Value=8;",
            "C c=new();c.Items[0]=8;", "C c=new();Span<int> view=c.Items;", "C c=new();c.Values.Add(7);",
            "C c=new();var view=View(in c);c=new();int n=view[0];",
            "C c=new();C moved=c;int n=c.Value;", "C c=new();int n=c.Hidden;"
        ];
        const string methods="static void Write(ref int x){}static void Out(out int x){x=0;}static void Borrow(in int x){}static ReadOnlySpan<int> View(in C c)=>c.Items;";
        for(int i=0;i<bodies.Length;i++)yield return ["body-"+i,Source(types,bodies[i]+"return 0;",methods)];
        yield return ["implicit-missing-owner",Source("class C{public Leaf Item{get;}}","C c=new();return 0;")];
        yield return ["initializer-cannot-repair",Source("class C{public Leaf Item{get;}}","C c=new(){Item=new()};return 0;")];
        yield return ["temporary-view",Source("class C{public int[] Items{get;}public C(){Items=new int[]{7};}}","var view=View();return view[0];","static ReadOnlySpan<int> View()=>new C().Items;")];
        yield return ["property-ref-return",Source("class C{public int Value{get;}}","return 0;","static ref readonly int View(in C c)=>ref c.Value;")];
        yield return ["private-read",Source("class C{int Value{get;}}","C c=new();return c.Value;")];
    }

    [Theory] [MemberData(nameof(Invalid))]
    public void Invalid_storage_and_unused_templates_are_rejected(string name,string source)
    {
        _=name;var c=FrontendTests.Compile(source);Assert.False(c.Success);Assert.NotEmpty(c.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Fact]
    public void Auto_properties_keep_field_layout_and_do_not_create_getter_functions()
    {
        var c=FrontendTests.Compile(Source("class C{public Leaf Item{get;}public int Tag{get;}public C(Leaf item){Item=item;Tag=7;}}","C c=new(new());return c.Tag;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var type=Assert.Single(c.Hir!.Types,t=>t.Name=="C");
        Assert.Equal(8,TargetLayout.Get(type).Size);Assert.Equal(16,TargetLayout.GetObjectPayload(type).Size);
        Assert.Equal(new[]{0,8},TargetLayout.GetObjectPayload(type).Fields.Select(f=>f.Offset));
        Assert.Equal(new[]{"Item","Tag"},type.Fields.Select(f=>f.Name));
        Assert.All(type.Fields,f=>{Assert.True(f.IsReadOnly);Assert.True(f.IsInitOnlyProperty);});
        Assert.DoesNotContain(c.Hir.Functions,f=>f.Symbol.Name.StartsWith("<get_",StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_owned_property_is_rejected_by_both_initialization_analyses()
    {
        var c=FrontendTests.Compile(Source("class C{public Leaf Item{get;}public C(){}}","return 0;"));
        Assert.False(c.Success);Assert.Contains(c.Diagnostics,d=>d.Code=="SHP2001");Assert.Contains(c.Diagnostics,d=>d.Code=="OWN2001");
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("class C{public Leaf Item{get;}public C(Leaf item){Item=item;}}","C c=new(new(){Value=7});return c.Item.Value;"),["a1:4","a2:8","d1","d2"]);
        yield return (Source("class C{public Leaf Item{get;}public C(int n){Item=new(){Value=1};Item=new(){Value=n};}}","C c=new(7);return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("class C<T>{public T Value{get;}public C(T n){Value=n;}}","C<Leaf> c=new(new(){Value=7});return c.Value.Value;"),["a1:4","a2:8","d1","d2"]);
        yield return (Source("class C{public int[] Items{get;}public C(int n){Items=new int[]{n};}}","C c=new(7);ReadOnlySpan<int> view=c.Items;int n=view[0];c=new(1);return n;"),["a1:16","a2:4","a3:16","a4:4","d2","d1","d4","d3"]);
        yield return (Source("class C{public string Text{get;}public C(int n){Text=$\"{1}\";Text=$\"{n}\";}}","C c=new(7);return c.Text==\"7\"?7:0;"),["a1:16","a2:1","a3:1","d2","d3","d1"]);
    }
}
