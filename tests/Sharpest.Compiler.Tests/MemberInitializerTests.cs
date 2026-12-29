using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MemberInitializerTests
{
    private static string Source(string types,string body,string methods="")=>AutoPropertySetterTests.Source(types,body,methods);
    private static object[] Case(string name,string types,string body,int allocations=1)=>[name,Source(types,body),allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("field","class C{public int Value=7;}","C c=new();return c.Value;");
        yield return Case("get","class C{public int Value{get;}=7;}","C c=new();return c.Value;");
        yield return Case("set","class C{public int Value{get;set;}=7;}","C c=new();return c.Value;");
        yield return Case("init","class C{public int Value{get;init;}=7;}","C c=new();return c.Value;");
        yield return Case("readonly","class C{public readonly int Value=7;}","C c=new();return c.Value;");
        yield return Case("private","class C{int value=7;public int Read()=>value;}","C c=new();return c.Read();");
        yield return Case("private-init","class C{public int Value{get;private init;}=7;}","C c=new();return c.Value;");
        yield return Case("static-getter","class C{static int Seed=>7;public int Value=Seed;}","C c=new();return c.Value;");
        yield return Case("method","class C{static int Seed()=>7;public int Value=Seed();}","C c=new();return c.Value;");
        yield return Case("multi-declarator","class C{public int A=3,B=4;}","C c=new();return c.A+c.B;");
        yield return Case("constructor","class C{public int Value=1;public C(int n){Value+=n;}}","C c=new(6);return c.Value;");
        yield return Case("shadow","class C{static int Seed=>7;public int Value=Seed;public C(int Seed){}}","C c=new(1);return c.Value;");
        yield return Case("caller-scope","class C{static int Seed=>7;public int Value=Seed;}","int Seed=1;C c=new();return c.Value;");
        yield return Case("constructor-return","class C{public int Value{get;}=7;public C(){return;}}","C c=new();return c.Value;");
        yield return Case("get-constructor-overwrite","class C{public int Value{get;}=1;public C(){Value=7;}}","C c=new();return c.Value;");
        yield return Case("object-overwrite","class C{public int Value{get;init;}=1;}","C c=new(){Value=7};return c.Value;");
        yield return Case("full-order","class C{public int Value{get;init;}=1;public C(int n){Value+=n;}}","C c=new(2){Value=7};return c.Value;");
        yield return Case("owned","class C{public Leaf Item=new(){Value=7};}","C c=new();return c.Item.Value;",2);
        yield return Case("owned-get","class C{public Leaf Item{get;}=new(){Value=7};}","C c=new();return c.Item.Value;",2);
        yield return Case("owned-overwrite","class C{public Leaf Item{get;init;}=new();}","C c=new(){Item=new(){Value=7}};return c.Item.Value;",3);
        yield return Case("owned-constructor-overwrite","class C{public Leaf Item{get;}=new();public C(){Item=new(){Value=7};}}","C c=new();return c.Item.Value;",3);
        yield return Case("owned-derived-overwrite","class C{public Leaf Item{get;}=new(){Value=1};public C(){Item=new(){Value=Item.Value+6};}}","C c=new();return c.Item.Value;",3);
        yield return Case("partial-required","class C{public Leaf A=new(){Value=3};public Leaf B;}","C c=new(){B=new(){Value=4}};return c.A.Value+c.B.Value;",3);
        yield return Case("private-required","class C{Leaf A=new(){Value=3};public Leaf B;public int Read()=>A.Value+B.Value;}","C c=new(){B=new(){Value=4}};return c.Read();",3);
        yield return Case("independent","class C{public Leaf Item=new(){Value=7};}","C a=new();C b=new();a.Item.Value=1;return b.Item.Value;",4);
        yield return Case("array","class C{public int[] Items={7};}","C c=new();return c.Items[0];",2);
        yield return Case("owned-array","class C{public Leaf[] Items={new(){Value=7}};}","C c=new();return c.Items[0].Value;",3);
        yield return Case("string","class C{public string Text{get;}=$\"{7}\";}","C c=new();return c.Text==\"7\"?7:0;",2);
        yield return Case("generic-call","class C{static T Identity<T>(T value)=>value;public int Value=Identity(7);}","C c=new();return c.Value;");
        yield return Case("generic-field","class C<T>{public int Value=7;}","C<Leaf> c=new();return c.Value;");
        yield return Case("generic-default","class C<T>where T:unmanaged{public T Value{get;init;}=default;}","C<int> c=new();return c.Value==0?7:0;");
        yield return Case("generic-private","class C<T>{static int Seed=>7;public int Value=Seed;}","C<bool> a=new();C<int> b=new();return a.Value==b.Value?7:0;",2);
        yield return Case("generic-owned","class C<T>{public Leaf Item{get;init;}=new(){Value=7};public T Extra;}","C<Leaf> c=new(){Extra=new()};return c.Item.Value;",3);
        yield return Case("generic-struct","struct C<T>{public int Value=7;public C(int n){Value+=n;}}","C<Leaf> c=new(0);return c.Value;",0);
        yield return Case("struct","struct C{public int Value=7;public C(){}}","C c=new();return c.Value;",0);
        yield return Case("readonly-struct","readonly struct C{public int Value{get;init;}=7;public C(){}}","C c=new();return c.Value;",0);
        yield return Case("struct-owned","struct C{public Leaf Item{get;}=new(){Value=7};public C(){}}","C c=new();return c.Item.Value;",1);
        yield return Case("struct-owned-overwrite","readonly struct C{public Leaf Item{get;init;}=new();public C(){}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;",2);
        yield return Case("struct-implicit-zero","struct C{public int Value=7;public C(int n){Value+=n;}}","C c=new();return c.Value==0?7:0;",0);
        yield return Case("struct-default","struct C{public int Value=7;public C(){}}","C c=default;return c.Value==0?7:0;",0);
        yield return Case("struct-array-zero","struct C{public int Value=7;public C(){}}","C[] a=new C[1];return a[0].Value==0?7:0;");
        yield return Case("nested-struct-zero","struct S{public int Value=7;public S(){}}class C{public S Data;}","C c=new();return c.Data.Value==0?7:0;");
        yield return Case("nested-struct-explicit","struct S{public int Value=7;public S(){}}class C{public S Data=new();}","C c=new();return c.Data.Value;");
        yield return Case("borrowing-aggregate","readonly ref struct C{public readonly int Tag=7;public readonly ReadOnlySpan<int> Items;public C(ReadOnlySpan<int> items){Items=items;}}","int[] a={1};C c=new(a);return c.Tag;",1);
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
        using var directory=new TestDirectory();var build=await NativeBuild.BuildAsync(c,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    public static IEnumerable<object[]> Invalid()
    {
        string[] types=[
            "class C{public int Value=this.Read();int Read()=>7;}",
            "class C{int seed;public int Value=seed;}",
            "class C{int Seed=>7;public int Value=Seed;}",
            "class C{int Seed()=>7;public int Value=Seed();}",
            "class C{public int Value=seed;public C(int seed){}}",
            "class C{public int Value{get;init;}=true;}",
            "class C{public int Value=Unknown();}",
            "class C<T>{public int Value=default(T);}",
            "class C<T>{public T Value=7;}",
            "class C<T>{public T Value=default;}",
            "class C<T>{public int Value=Unknown();}",
            "class C<T>{int Seed=>7;public int Value=Seed;}",
            "struct C{public int Value=7;}",
            "struct C{public int Value{get;init;}=7;}",
            "struct C<T>{public int Value=7;}",
            "class C{public Leaf A=new();public Leaf B;public C(){}}",
            "class C{public Leaf A=new();public Leaf B;public C(int n){if(n==0)return;B=new();}}",
            "class C{public int Value{get;}=7;public void Bad(){Value=1;}}",
            "class C{public int Value{get;init;}=7;public void Bad(){Value=1;}}",
            "class C{public readonly int Value=7;public void Bad(){Value=1;}}",
            "class C{public Leaf Item{get;}=new();public Leaf Bad()=>Item;}",
            "class C{public int[] Items{get;}={7};public void Bad(){Items[0]=1;}}",
            "class C{public int[] Items{get;init;}={7};public C(){ReadOnlySpan<int> view=Items;Items=new int[]{1};int n=view[0];}}",
            "class C{public int Value{get;set;init;}=7;}",
            "class C{public static int Value=7;}",
            "class C{public static int Value{get;}=7;}",
            "readonly ref struct C{public readonly ReadOnlySpan<int> Items=new int[]{7};public C(ReadOnlySpan<int> items){}}"
        ];
        for(int i=0;i<types.Length;i++)yield return ["declaration-"+i,Source(types[i],"return 0;")];
        yield return ["caller-local",Source("class C{public int Value=seed;}","int seed=7;C c=new();return c.Value;")];
        yield return ["missing-required",Source("class C{public Leaf A=new();public Leaf B;}","C c=new();return 0;")];
        yield return ["duplicate-explicit",Source("class C{public int Value=1;}","C c=new(){Value=3,Value=7};return 0;")];
        yield return ["private-write",Source("class C{public int Value{get;private init;}=1;}","C c=new(){Value=7};return 0;")];
        yield return ["get-write",Source("class C{public int Value{get;}=1;}","C c=new(){Value=7};return 0;")];
    }
    [Theory] [MemberData(nameof(Invalid))]
    public void Invalid_initializers_permissions_and_lifetimes_are_rejected(string name,string source)
    {
        _=name;var c=FrontendTests.Compile(source);Assert.False(c.Success);Assert.NotEmpty(c.Diagnostics);
        Assert.Throws<InvalidOperationException>(()=>c.EmitLlvm());
    }

    [Fact]
    public void Declaration_initializers_preserve_the_storage_layout()
    {
        var c=FrontendTests.Compile(Source("class C{public Leaf Item{get;init;}=new();public int Tag=7;}","C c=new();return c.Tag;"));
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var type=Assert.Single(c.Hir!.Types,t=>t.Name=="C");
        Assert.Equal(8,TargetLayout.Get(type).Size);Assert.Equal(16,TargetLayout.GetObjectPayload(type).Size);
        Assert.Equal(new[]{0,8},TargetLayout.GetObjectPayload(type).Fields.Select(f=>f.Offset));
        var initializers=c.Hir.Functions.Where(f=>f.Symbol.Name.StartsWith("<init_",StringComparison.Ordinal)).ToArray();
        Assert.Equal(2,initializers.Length);Assert.All(initializers,f=>{Assert.Null(f.Symbol.Receiver);Assert.Empty(f.Symbol.Parameters);});
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("class C{public Leaf Item=new();}","C c=new(){Item=new(){Value=7}};return c.Item.Value;"),["a1:8","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("class C{public Leaf Item{get;init;}=new();public C(Leaf n){Item=n;}}","C c=new(new()){Item=new(){Value=7}};return c.Item.Value;"),["a1:4","a2:8","a3:4","d3","a4:4","d1","d4","d2"]);
        yield return (Source("class C{public Leaf A=new(){Value=3},B=new(){Value=4};}","C c=new();return c.A.Value+c.B.Value;"),["a1:16","a2:4","a3:4","d2","d3","d1"]);
        yield return (Source("readonly struct C{public Leaf Item{get;init;}=new();public C(){}}","C c=new(){Item=new(){Value=7}};return c.Item.Value;"),["a1:4","a2:4","d1","d2"]);
        yield return (Source("class C{public int[] Items={7};}","C a=new();C b=new();return b.Items[0];"),["a1:16","a2:4","a3:16","a4:4","d4","d3","d2","d1"]);
        yield return (Source("class C{public int[] A=new int[1];public int[] B{get;}=new int[2];public int[] D=new int[3];public int[] E{get;init;}=new int[4];}","C c=new();return c.A.Length+c.B.Length+c.D.Length+c.E.Length-3;"),["a1:64","a2:4","a3:8","a4:12","a5:16","d2","d3","d4","d5","d1"]);
    }
}
