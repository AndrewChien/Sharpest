using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class AutoPropertySetterTests
{
    private const string ReadOnly="[Sharpest.CompilerServices.ReadOnlyReceiver]";
    private const string AttributeDefinition="namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    internal static string Source(string types,string body,string methods="")=>
        "using System;using System.Collections.Generic;class Leaf{public int Value;}struct Pair{public int Number;public Leaf Item;}"+
        types+"static class Program{static int Take(Leaf value)=>value.Value;static int Read(in Leaf value)=>value.Value;"+
        "static int Mark(ref int trace,int n){trace=trace*10+n;return n;}"+methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name,string types,string body,int allocations=1,string methods="")=>[name,Source(types,body,methods),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("class","class C{public int Value{get;set;}}","C c=new();c.Value=7;return c.Value;");
        yield return Case("struct","struct C{public int Value{get;set;}}","C c=new();c.Value=7;return c.Value;",0);
        yield return Case("accessor-order","class C{public int Value{set;get;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("initializer","class C{public int Value{get;set;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("private","class C{int Value{get;set;}public int Run(){Value=7;return Value;}}","C c=new();return c.Run();");
        yield return Case("private-set","class C{public int Value{get;private set;}public void Run(){Value=7;}}","C c=new();c.Run();return c.Value;");
        yield return Case("internal-set","class C{public int Value{get;internal set;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("internal-private","class C{internal int Value{get;private set;}public C(){Value=7;}}","C c=new();return c.Value;");
        yield return Case("shadow","class C{public int Value{get;private set;}public C(int Value){this.Value=Value;}}","C c=new(7);return c.Value;");
        yield return Case("default","class C{public bool? Flag{get;set;}public int Value{get;set;}}","C c=new();return c.Flag is null&&c.Value==0?7:0;");
        yield return Case("compound","class C{public int Value{get;set;}}","C c=new(){Value=1};c.Value+=3;c.Value*=2;c.Value--;return c.Value;");
        yield return Case("prefix-postfix","class C{public int Value{get;set;}}","C c=new(){Value=3};int old=c.Value++;int next=++c.Value;return old==3&&next==5&&c.Value==5?7:0;");
        yield return Case("assignment-result","class C{public int Value{get;set;}}","C c=new();int n=(c.Value=7);c.Value=1;return n;");
        yield return Case("struct-copy","struct C{public int Value{get;set;}}","C c=new(){Value=7};C d=c;d.Value=1;return c.Value;",0);
        yield return Case("struct-array","struct C{public int Value{get;set;}}","C[] values=new C[1];values[0].Value=7;return values[0].Value;",1);
        yield return Case("struct-ref","struct C{public int Value{get;set;}}","C c=new();Set(ref c);return c.Value;",0,"static void Set(ref C c){c.Value=7;}");
        yield return Case("nested-struct","struct S{public int Value{get;set;}}class C{public S Data;}","C c=new();c.Data.Value=7;return c.Data.Value;");
        yield return Case("temporary-class","class C{public int Value{get;set;}}","int trace=0;Make(ref trace).Value=Mark(ref trace,2);return trace==12?7:0;",1,"static C Make(ref int trace){Mark(ref trace,1);return new();}");
        yield return Case("temporary-compound","class C{public int Value{get;set;}}","int trace=0;int n=(Make(ref trace).Value+=Mark(ref trace,2));return trace==12&&n==7?7:0;",1,"static C Make(ref int trace){Mark(ref trace,1);return new(){Value=5};}");
        yield return Case("indexed-receiver-once","struct C{public int Value{get;set;}}","C[] values=new C[1];int trace=0;values[Index(ref trace)].Value+=Mark(ref trace,2);return trace==12&&values[0].Value==2?7:0;",1,"static int Index(ref int trace){Mark(ref trace,1);return 0;}");
        yield return Case("compound-old-snapshot","class C{public int Value{get;set;}}","C c=new(){Value=3};c.Value+=(c.Value=4);return c.Value;");
        yield return Case("owned-initializer","class C{public Leaf Item{get;set;}}","C c=new(){Item=new(){Value=7}};return Read(c.Item);",2);
        yield return Case("owned-replace","class C{public Leaf Item{get;set;}}","C c=new(){Item=new(){Value=1}};c.Item=new(){Value=7};return c.Item.Value;",3);
        yield return Case("owned-derived-replace","class C{public Leaf Item{get;set;}}","C c=new(){Item=new(){Value=1}};c.Item=new(){Value=c.Item.Value+6};return c.Item.Value;",3);
        yield return Case("owned-result-read","class C{public Leaf Item{get;set;}}","C c=new(){Item=new()};return Read(c.Item=new(){Value=7});",3);
        yield return Case("owned-result-field","class C{public Leaf Item{get;set;}}","C c=new(){Item=new()};return (c.Item=new(){Value=7}).Value;",3);
        yield return Case("owned-result-view","class C{public int[] Items{get;set;}}","C c=new(){Items=new int[0]};ReadOnlySpan<int> view=(c.Items=new int[]{7});return view[0];",2);
        yield return Case("owned-result-return","class C{public int[] Items{get;set;}}","C c=new(){Items=new int[0]};var view=Replace(ref c);return view[0];",2,"static ReadOnlySpan<int> Replace(ref C c)=>(c.Items=new int[]{7});");
        yield return Case("owned-struct","struct C{public Leaf Item{get;set;}}","C c=new(){Item=new(){Value=1}};c.Item=new(){Value=7};return c.Item.Value;",2);
        yield return Case("constructor-overwrite","class C{public Leaf Item{get;set;}public C(){Item=new();}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;",3);
        yield return Case("struct-constructor-overwrite","struct C{public Leaf Item{get;set;}public C(Leaf n){Item=n;}}","C c=new(new()){Item=new(){Value=7}};return c.Item.Value;",2);
        yield return Case("branch-init","class C{public Leaf Item{get;set;}public C(int n){if(n==7){Item=new(){Value=n};return;}Item=new();}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("view-last-use","class C{public int[] Items{get;set;}}","C c=new(){Items=new int[]{7}};ReadOnlySpan<int> view=c.Items;int n=view[0];c.Items=new int[]{1};return n;",3);
        yield return Case("string-replace","class C{public string Text{get;set;}}","C c=new(){Text=$\"{1}\"};c.Text=$\"{7}\";return c.Text==\"7\"?7:0;",3);
        yield return Case("string-append","class C{public string Text{get;set;}}","C c=new(){Text=$\"{7}\"};c.Text+=\"!\";return c.Text==\"7!\"?7:0;",2);
        yield return Case("generic-cross-private","class C<T>{public T Value{get;private set;}public C(T n){Value=n;}public void Put(ref C<int> other){other.Value=7;}}","C<int> c=new(0);C<bool> d=new(false);d.Put(ref c);return c.Value;",2);
        yield return Case("generic-copy","class C<T>{public T Value{get;set;}}","C<int> c=new(){Value=1};c.Value=7;return c.Value;");
        yield return Case("generic-owned","class C<T>{public T Value{get;set;}public C(T n){Value=n;}}","C<Leaf> c=new(new());c.Value=new(){Value=7};return c.Value.Value;",3);
        yield return Case("generic-private","class C<T>{public T Value{get;private set;}public C(T n){Value=n;}public void Set(T n){Value=n;}}","C<Leaf> c=new(new());c.Set(new(){Value=7});return c.Value.Value;",3);
        yield return Case("interface","interface I{int Value{get;}}class C:I{public int Value{get;set;}}","C c=new(){Value=7};return Get(ref c);",1,"static int Get<T>(ref T c) where T:I=>c.Value;");
        yield return Case("interface-private-set","interface I{"+ReadOnly+"int Value{get;}}class C:I{public int Value{get;private set;}public C(){Value=7;}}","C c=new();return Get(in c);",1,"static int Get<T>(in T c) where T:I=>c.Value;");
        yield return Case("generic-interface","interface I<U>{U Value{get;}}struct C<U>:I<U> where U:unmanaged{public U Value{get;set;}}","C<int> c=new(){Value=7};return Get<C<int>,int>(ref c);",0,"static U Get<T,U>(ref T c) where T:I<U> =>c.Value;");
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
            "class C{public int Value{get;set;init;}}", "class C{public int Value{get;set;}=true;}",
            "class C{public static int Value{get;set;}}", "static class C{public int Value{get;set;}}",
            "readonly struct C{public int Value{get;set;}}", "readonly record struct C(int N){public int Value{get;set;}}",
            "class C{public int Value{set;}}", "class C{public int Value{get;get;}}",
            "class C{public int Value{get;public set;}}", "class C{private int Value{get;private set;}}",
            "class C{internal int Value{get;internal set;}}", "class C{public int Value{private get;set;}}",
            "class C{public int Value{get;protected set;}}", "class C{public int Value{get;private protected set;}}",
            "class C{public int Value{get;[Unknown]set;}}", "class C{public int Value{get=>7;set;}}",
            "class C{public int Value{get;set{}}}", "class C{public ref int Value{get;set;}}",
            "class C{public Span<int> Value{get;set;}}", "class C{public ReadOnlySpan<int> Value{get;set;}}",
            "class C{public Leaf Item{get;set;}public C(){}}",
            "class C{public Leaf Item{get;set;}public C(int n){if(n==7)return;Item=new();}}",
            "class C{public Leaf Item{get;set;}public C(){Item.Value=7;}}",
            "class C<T>{public T Value{get;set;}public C(){}}",
            "interface I{Leaf Value{get;}}class C:I{public Leaf Value{get;set;}}",
            "interface I<T>{T Value{get;}}class C<T>:I<T>{public T Value{get;set;}}",
            "interface I{int Value{get;set;init;}}", "class C{public int Value{get;set;}public int Value;}"
        ];
        for(int i=0;i<declarations.Length;i++)yield return ["declaration-"+i,Source(declarations[i],"return 0;")];
        const string types="class C{public int Value{get;set;}public Leaf Item{get;set;}public int[] Items{get;set;}public List<int> Values{get;set;}public C(){Item=new();Items=new int[]{7};Values=new(1);}}struct S{public int Value{get;set;}}";
        string[] bodies=[
            "C c=new();ref int x=ref c.Value;", "C c=new();ref readonly int x=ref c.Value;",
            "C c=new();Write(ref c.Value);", "C c=new();Borrow(in c.Value);", "C c=new();Output(out c.Value);",
            "C c=new();(int)c.Value=7;",
            "C c=new();Leaf moved=c.Item;", "C c=new();Take(c.Item);", "C c=new();c.Item.Value=7;",
            "C c=new();c.Items[0]=7;", "C c=new();Span<int> view=c.Items;", "C c=new();c.Values.Add(7);",
            "C c=new();c.Item=c.Item;", "C c=new();Leaf moved=(c.Item=new());", "C c=new();Take(c.Item=new());",
            "C c=new();(c.Item=new()).Value=7;", "C c=new();Span<int> view=(c.Items=new int[]{7});",
            "C c=new();ReadOnlySpan<int> view=c.Items;c.Items=new int[]{1};int n=view[0];",
            "C c=new();ReadOnlySpan<int> view=(c.Items=new int[]{7});c.Items=new int[]{1};int n=view[0];",
            "MakeStruct().Value=7;",
            "S[] values=new S[1];foreach(var s in values){s.Value=7;}"
        ];
        const string methods="static void Write(ref int x){}static void Borrow(in int x){}static void Output(out int x){x=0;}static S MakeStruct()=>new();";
        for(int i=0;i<bodies.Length;i++)yield return ["body-"+i,Source(types,bodies[i]+"return 0;",methods)];
        yield return ["in-class",Source(types,"return 0;","static void Bad(in C c){c.Value=7;}")];
        yield return ["in-struct",Source(types,"return 0;","static void Bad(in S s){s.Value=7;}")];
        yield return ["private-write",Source("class C{public int Value{get;private set;}}","C c=new();c.Value=7;return 0;")];
        yield return ["private-initializer",Source("class C{public int Value{get;private set;}}","C c=new(){Value=7};return 0;")];
        yield return ["private-generic",Source("class C<T>{public T Value{get;private set;}}","C<int> c=new(){Value=7};return 0;")];
        yield return ["missing-owned",Source("class C{public Leaf Item{get;set;}}","C c=new();return 0;")];
        yield return ["initializer-cannot-repair",Source("class C{public Leaf Item{get;set;}public C(){}}","C c=new(){Item=new()};return 0;")];
        yield return ["struct-property-snapshot",Source("struct S{public int N{get;set;}}class C{public S Data{get;set;}}","C c=new();c.Data.N=7;return 0;")];
        yield return ["readonly-owner",Source("class C{public int Value{get;set;}}struct S{public readonly C Item;public S(){Item=new();}public void Bad(){Item.Value=7;}}","return 0;")];
        yield return ["interface-no-write",Source("interface I{int Value{get;}}","return 0;","static void Bad<T>(ref T value)where T:I{value.Value=7;}")];
        yield return ["property-ref-return",Source("class C{public int Value{get;set;}}","return 0;","static ref int Bad(C c)=>ref c.Value;")];
        yield return ["result-return-local",Source(types,"return 0;","static ReadOnlySpan<int> Bad(){C c=new();return c.Items=new int[]{7};}")];
        yield return ["result-return-owned-parameter",Source(types,"return 0;","static ReadOnlySpan<int> Bad(C c)=>c.Items=new int[]{7};")];
        yield return ["temporary-result-view",Source(types,"ReadOnlySpan<int> view=(new C().Items=new int[]{7});return view[0];")];
    }

    [Theory] [MemberData(nameof(Invalid))]
    public void Invalid_storage_permissions_and_lifetimes_are_rejected(string name,string source)
    {
        _=name;var c=FrontendTests.Compile(source);Assert.False(c.Success);Assert.NotEmpty(c.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Fact]
    public void Setters_are_fields_in_the_layout_and_not_generated_calls()
    {
        var c=FrontendTests.Compile(Source("class C{public Leaf Item{get;set;}public int Tag{get;private set;}public C(Leaf item){Item=item;Tag=7;}}","C c=new(new());return c.Tag;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var type=Assert.Single(c.Hir!.Types,t=>t.Name=="C");
        Assert.Equal(8,TargetLayout.Get(type).Size);Assert.Equal(16,TargetLayout.GetObjectPayload(type).Size);
        Assert.Equal(new[]{0,8},TargetLayout.GetObjectPayload(type).Fields.Select(f=>f.Offset));
        Assert.All(type.Fields,f=>{Assert.True(f.IsAutoProperty);Assert.True(f.HasSetter);Assert.False(f.IsReadOnly);});
        Assert.True(type.Fields[0].IsSetterAccessibleOutsideType);Assert.False(type.Fields[1].IsSetterAccessibleOutsideType);
        Assert.DoesNotContain(c.Hir.Functions,f=>f.Symbol.Name.StartsWith("<get_",StringComparison.Ordinal)||f.Symbol.Name.StartsWith("<set_",StringComparison.Ordinal));
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("class C{public Leaf Item{get;set;}}","C c=new(){Item=new(){Value=1}};c.Item=new(){Value=7};return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("class C{public Leaf Item{get;set;}public C(){Item=new();}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("struct C{public Leaf Item{get;set;}}","C c=new(){Item=new(){Value=1}};c.Item=new(){Value=7};return c.Item.Value;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("class C{public int[] Items{get;set;}}","C c=new(){Items=new int[]{7}};ReadOnlySpan<int> view=c.Items;int n=view[0];c.Items=new int[]{1};return n;"),["a1:16","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("class C{public Leaf Item{get;set;}}","C c=new(){Item=new()};return Read(c.Item=new(){Value=7});"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
    }
}
