using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InitPropertyTests
{
    private const string AttributeDefinition="namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private static string Source(string types,string body,string methods="")=>AutoPropertySetterTests.Source(types,body,methods);
    private static object[] Case(string name,string types,string body,int allocations=1,string methods="")=>[name,Source(types,body,methods),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("class","class C{public int Value{get;init;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("struct","struct C{public int Value{get;init;}}","C c=new(){Value=7};return c.Value;",0);
        yield return Case("readonly-struct","readonly struct C{public int Value{get;init;}}","C c=new(){Value=7};return c.Value;",0);
        yield return Case("accessor-order","class C{public int Value{init;get;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("defaults","class C{public int Value{get;init;}public bool? Flag{get;init;}}","C c=new();return c.Value==0&&c.Flag is null?7:0;");
        yield return Case("constructor","class C{public int Value{get;init;}public C(int n){Value=n;}}","C c=new(7);return c.Value;");
        yield return Case("constructor-overwrite","class C{public int Value{get;init;}public C(){Value=1;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("struct-constructor","struct C{public int Value{get;init;}public C(int n){Value=n;}}","C c=new(1){Value=7};return c.Value;",0);
        yield return Case("readonly-constructor","readonly struct C{public int Value{get;init;}public C(int n){Value=n;}}","C c=new(1){Value=7};return c.Value;",0);
        yield return Case("constructor-shadow","class C{public int Value{get;init;}public C(int Value){this.Value=Value;}}","C c=new(7);return c.Value;");
        yield return Case("constructor-compound","class C{public int Value{get;init;}public C(){Value=1;Value+=6;}}","C c=new();return c.Value;");
        yield return Case("constructor-increments","class C{public int Value{get;init;}public C(){Value=5;Value++;++Value;}}","C c=new();return c.Value;");
        yield return Case("parenthesized-this","class C{public int Value{get;init;}public C(){(this).Value=7;}}","C c=new();return c.Value;");
        yield return Case("parenthesized-target","class C{public int Value{get;init;}public C(){(Value)=7;}}","C c=new();return c.Value;");
        yield return Case("private-init","class C{public int Value{get;private init;}public C(){Value=7;}}","C c=new();return c.Value;");
        yield return Case("internal-init","class C{public int Value{get;internal init;}}","C c=new(){Value=7};return c.Value;");
        yield return Case("private-factory","class C{public int Value{get;private init;}public static C Make()=>new(){Value=7};}","C c=C.Make();return c.Value;");
        yield return Case("private-instance-factory","class C{public int Value{get;private init;}public C Make()=>new(){Value=7};}","C seed=new();C c=seed.Make();return c.Value;",2);
        yield return Case("private-property","class C{int Value{get;init;}public C(){Value=7;}public int Read()=>Value;}","C c=new();return c.Read();");
        yield return Case("internal-private","class C{internal int Value{get;private init;}public C(){Value=7;}}","C c=new();return c.Value;");
        yield return Case("initializer-order","class C{public int Value{get;init;}public C(int n){Value=n;}}","int trace=0;C c=new(Mark(ref trace,1)){Value=Mark(ref trace,2)};return trace==12&&c.Value==2?7:0;");
        yield return Case("copy-snapshot","struct C{public int Value{get;init;}}","C c=new(){Value=7};C d=c;c=new(){Value=1};return d.Value;",0);
        yield return Case("nested","struct S{public int Value{get;init;}}class C{public S Data{get;init;}}","C c=new(){Data=new(){Value=7}};return c.Data.Value;");
        yield return Case("owned","class C{public Leaf Item{get;init;}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;",2);
        yield return Case("owned-struct","struct C{public Leaf Item{get;init;}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;",1);
        yield return Case("readonly-owned","readonly struct C{public Leaf Item{get;init;}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;",1);
        yield return Case("owned-overwrite","class C{public Leaf Item{get;init;}public C(){Item=new();}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;",3);
        yield return Case("owned-struct-overwrite","readonly struct C{public Leaf Item{get;init;}public C(Leaf n){Item=n;}}","C c=new(new()){Item=new(){Value=7}};return c.Item.Value;",2);
        yield return Case("owned-constructor-result","class C{public Leaf Item{get;init;}public C(){Item=new();int n=(Item=new(){Value=7}).Value;}}","C c=new();return c.Item.Value;",3);
        yield return Case("owned-constructor-derived","class C{public Leaf Item{get;init;}public C(){Item=new(){Value=1};Item=new(){Value=Item.Value+6};}}","C c=new();return c.Item.Value;",3);
        yield return Case("owned-branch","class C{public Leaf Item{get;init;}public C(int n){if(n==7){Item=new(){Value=n};return;}Item=new();}}","C c=new(7);return c.Item.Value;",2);
        yield return Case("string","class C{public string Text{get;init;}}","C c=new(){Text=$\"{7}\"};return c.Text==\"7\"?7:0;",2);
        yield return Case("array-view","class C{public int[] Items{get;init;}}","C c=new(){Items=new int[]{7}};ReadOnlySpan<int> view=c.Items;return view[0];",2);
        yield return Case("borrowed-return","class C{public int[] Items{get;init;}}","C c=new(){Items=new int[]{7}};var view=View(in c);return view[0];",2,"static ReadOnlySpan<int> View(in C c)=>c.Items;");
        yield return Case("owner-last-use","class C{public int[] Items{get;init;}}","C c=new(){Items=new int[]{7}};ReadOnlySpan<int> view=c.Items;int n=view[0];c=new(){Items=new int[0]};return n;",3);
        yield return Case("generic-copy","class C<T>{public T Value{get;init;}}","C<int> c=new(){Value=7};return c.Value;");
        yield return Case("generic-owned","class C<T>{public T Value{get;init;}public C(T n){Value=n;}}","C<Leaf> c=new(new()){Value=new(){Value=7}};return c.Value.Value;",3);
        yield return Case("generic-struct","struct C<T>{public T Value{get;init;}}","C<int> c=new(){Value=7};return c.Value;",0);
        yield return Case("generic-readonly","readonly struct C<T>{public T Value{get;init;}}","C<Leaf> c=new(){Value=new(){Value=7}};return c.Value.Value;",1);
        yield return Case("generic-cross-private","class C<T>{public T Value{get;private init;}public static C<int> Make()=>new(){Value=7};}","C<int> c=C<bool>.Make();return c.Value;");
        yield return Case("interface","interface I{int Value{get;}}class C:I{public int Value{get;init;}}","C c=new(){Value=7};return Get(ref c);",1,"static int Get<T>(ref T c)where T:I=>c.Value;");
        yield return Case("readonly-interface","interface I{[Sharpest.CompilerServices.ReadOnlyReceiver]int Value{get;}}readonly struct C:I{public int Value{get;init;}}","C c=new(){Value=7};return Get(in c);",0,"static int Get<T>(in T c)where T:I=>c.Value;");
        yield return Case("generic-interface","interface I<U>{U Value{get;}}struct C<U>:I<U>where U:unmanaged{public U Value{get;init;}}","C<int> c=new(){Value=7};return Get<C<int>,int>(ref c);",0,"static U Get<T,U>(ref T c)where T:I<U> =>c.Value;");
        yield return Case("borrowed-aggregate","readonly ref struct C{public ReadOnlySpan<int> Items{get;init;}public C(ReadOnlySpan<int> items){Items=items;}}","int[] items={7};C c=new(items);return c.Items[0];",1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name,string source,int allocations)
    {
        _=name;Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source+AttributeDefinition));
        var c=FrontendTests.Compile(source);Assert.True(c.Success,string.Join("\n",c.Diagnostics));
        var result=c.InterpretWithResources();Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);Assert.Equal(allocations,result.DropCount);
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
            "class C{public int Value{get;set;init;}}", "class C{public int Value{init;}}",
            "class C{public int Value{get;init;init;}}", "class C{public int Value{get;init;}=true;}",
            "class C{public static int Value{get;init;}}", "static class C{public int Value{get;init;}}",
            "class C{public ref int Value{get;init;}}", "class C{public int Value{get=>7;init;}}",
            "class C{public int Value{get;init{}}}", "class C{public int Value{get;public init;}}",
            "class C{private int Value{get;private init;}}", "class C{internal int Value{get;internal init;}}",
            "class C{public int Value{private get;init;}}", "class C{public int Value{get;protected init;}}",
            "class C{public int Value{get;[Unknown]init;}}", "class C{public Span<int> Value{get;init;}}",
            "class C{public int Value{get;init;}public int Value;}", "class C{public int C{get;init;}}",
            "interface I{int Value{get;init;}}", "readonly record struct C(int N){public int Value{get;init;}}",
            "class C{public Leaf Item{get;init;}public C(){}}", "class C<T>{public T Value{get;init;}public C(){}}",
            "class C{public Leaf Item{get;init;}public C(int n){if(n==7)return;Item=new();}}",
            "class C{public Leaf Item{get;init;}public C(){Item.Value=7;}}",
            "class C{public Leaf Item{get;init;}public C(){Item=new();Leaf moved=(Item=new());}}",
            "class C{public int Value{get;init;}public void Bad(){Value=7;}}",
            "class C{public int Value{get;init;}public C(C other){other.Value=7;}}",
            "class C{public int Value{get;init;}public C(){C alias=this;alias.Value=7;}}",
            "class C<T>{public T Value{get;init;}public C(T n){Value=n;}public void Bad(T n){Value=n;}}",
            "class C{public int Value{get;init;}public C(){Bad(ref this.Value);}static void Bad(ref int n){}}"
        ];
        for(int i=0;i<declarations.Length;i++)yield return ["declaration-"+i,Source(declarations[i],"return 0;")];
        const string types="class C{public int Value{get;init;}public Leaf Item{get;init;}public int[] Items{get;init;}public C(){Item=new();Items=new int[]{7};}}";
        string[] bodies=[
            "C c=new();c.Value=7;", "C c=new();c.Value+=7;", "C c=new();c.Value++;",
            "C c=new();(c.Value)=7;", "C c=new();c.Item=new();", "new C().Value=7;",
            "C c=new();ref int n=ref c.Value;", "C c=new();Write(ref c.Value);", "C c=new();Output(out c.Value);",
            "C c=new();Borrow(in c.Value);", "C c=new();Leaf moved=c.Item;", "C c=new();Take(c.Item);",
            "C c=new();c.Item.Value=7;", "C c=new();c.Items[0]=7;", "C c=new();Span<int> view=c.Items;",
            "C c=new();var view=View(in c);c=new();int n=view[0];",
            "C c=new(){Value=1,Value=7};"
        ];
        const string methods="static void Write(ref int n){}static void Output(out int n){n=7;}static void Borrow(in int n){}static ReadOnlySpan<int> View(in C c)=>c.Items;";
        for(int i=0;i<bodies.Length;i++)yield return ["body-"+i,Source(types,bodies[i]+"return 0;",methods)];
        yield return ["struct-later-write",Source("struct C{public int Value{get;init;}}","C c=new(){Value=1};c.Value=7;return 0;")];
        yield return ["readonly-later-write",Source("readonly struct C{public int Value{get;init;}}","C c=new(){Value=1};c.Value=7;return 0;")];
        yield return ["private-initializer",Source("class C{public int Value{get;private init;}}","C c=new(){Value=7};return 0;")];
        yield return ["generic-private-initializer",Source("class C<T>{public T Value{get;private init;}}","C<int> c=new(){Value=7};return 0;")];
        yield return ["missing-owned",Source("class C{public Leaf Item{get;init;}}","C c=new();return 0;")];
        yield return ["initializer-cannot-repair",Source("class C{public Leaf Item{get;init;}public C(){}}","C c=new(){Item=new()};return 0;")];
        yield return ["owned-interface",Source("interface I{Leaf Value{get;}}class C:I{public Leaf Value{get;init;}}","return 0;")];
        yield return ["constructor-live-view",Source("class C{public int[] Items{get;init;}public C(){Items=new int[]{7};ReadOnlySpan<int> view=Items;Items=new int[]{1};int n=view[0];}}","return 0;")];
        yield return ["constructor-result-escape",Source("class C{public int[] Items{get;init;}public C(){Items=new int[]{7};ReadOnlySpan<int> view=(Items=new int[]{1});Items=new int[]{7};int n=view[0];}}","return 0;")];
        yield return ["temporary-view",Source("class C{public int[] Items{get;init;}}","return 0;","static ReadOnlySpan<int> Bad()=>new C(){Items=new int[]{7}}.Items;")];
        yield return ["in-write",Source(types,"return 0;","static void Bad(in C c){c.Value=7;}")];
        yield return ["ref-write",Source(types,"return 0;","static void Bad(ref C c){c.Value=7;}")];
        yield return ["owned-result-deep-write",Source("class C{public Leaf Item{get;init;}public C(){Item=new();(Item=new()).Value=7;}}","return 0;")];
    }

    [Theory] [MemberData(nameof(Invalid))]
    public void Invalid_initialization_permissions_and_lifetimes_are_rejected(string name,string source)
    {
        _=name;var c=FrontendTests.Compile(source);Assert.False(c.Success);Assert.NotEmpty(c.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Theory]
    [InlineData("class C{public int Value{get;init;}public void Bad(){Value=7;}}","return 0;")]
    [InlineData("class C{public int Value{get;init;}public C(C other){other.Value=7;}}","return 0;")]
    [InlineData("class C{public int Value{get;init;}}","C c=new();c.Value=7;return 0;")]
    [InlineData("struct C{public int Value{get;init;}}","C c=new();c.Value++;return 0;")]
    [InlineData("readonly struct C{public int Value{get;init;}}","C c=new();c.Value=7;return 0;")]
    public void Later_writes_report_the_init_context_diagnostic(string types,string body)
    {
        var c=FrontendTests.Compile(Source(types,body));Assert.False(c.Success);
        Assert.Contains(c.Diagnostics,d=>d.Code=="SHP3051");
    }

    [Fact]
    public void Init_access_is_a_static_rule_and_retains_field_layout()
    {
        var c=FrontendTests.Compile(Source("class C{public Leaf Item{get;init;}public int Tag{get;private init;}public C(){Item=new();Tag=7;}}","C c=new();return c.Tag;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var type=Assert.Single(c.Hir!.Types,t=>t.Name=="C");
        Assert.Equal(8,TargetLayout.Get(type).Size);Assert.Equal(16,TargetLayout.GetObjectPayload(type).Size);
        Assert.Equal(new[]{0,8},TargetLayout.GetObjectPayload(type).Fields.Select(f=>f.Offset));
        Assert.All(type.Fields,f=>{Assert.True(f.IsAutoProperty);Assert.True(f.HasInitSetter);Assert.True(f.IsReadOnly);Assert.False(f.HasSetter);});
        Assert.True(type.Fields[0].IsSetterAccessibleOutsideType);Assert.False(type.Fields[1].IsSetterAccessibleOutsideType);
        Assert.DoesNotContain(c.Hir.Functions,f=>f.Symbol.Name.StartsWith("<get_",StringComparison.Ordinal)||f.Symbol.Name.StartsWith("<set_",StringComparison.Ordinal));
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("class C{public Leaf Item{get;init;}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;"),["a1:8","a2:4","d2","d1"]);
        yield return (Source("class C{public Leaf Item{get;init;}public C(){Item=new();}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("readonly struct C{public Leaf Item{get;init;}public C(Leaf item){Item=item;}}","C c=new(new()){Item=new(){Value=7}};return c.Item.Value;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("class C{public Leaf Item{get;init;}public C(){Item=new();Item=new(){Value=7};}}","C c=new();return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("class C{public int[] Items{get;init;}}","C c=new(){Items=new int[]{7}};ReadOnlySpan<int> view=c.Items;int n=view[0];c=new(){Items=new int[0]};return n;"),["a1:16","a2:4","a3:16","d2","d1","d3"]);
    }
}
