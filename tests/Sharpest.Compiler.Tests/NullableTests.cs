using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NullableTests
{
    [Theory]
    [MemberData(nameof(NullableCases.All), MemberType=typeof(NullableCases))]
    public void Shared_values_match_csharp(string name,string source,int expected,int allocations)
    {
        _=name; _=allocations;
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source));
    }

    [Theory]
    [MemberData(nameof(NullableCases.All), MemberType=typeof(NullableCases))]
    public void Nullable_values_preserve_ownership(string name,string source,int expected,int allocations)
    {
        _=name;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(NullableCases.Native), MemberType=typeof(NullableCases))]
    public async Task Native_values_match_reference(string name,string source,int expected,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(expected,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("int x=null; return x;","SHP3029")]
    [InlineData("var x=null; return 0;","SHP3029")]
    [InlineData("Leaf x=null; return 0;","SHP3029")]
    [InlineData("int? x=true; return 0;","SHP1004")]
    [InlineData("int? x=7; x.Value=9; return 0;","SHP3004")]
    [InlineData("int? x=7; ref int y=ref x.Value; return y;","SHP3008")]
    [InlineData("int? x=7; ref bool y=ref x.HasValue; return 0;","SHP3008")]
    [InlineData("Leaf? x=new Leaf {Value=7}; Leaf y=x.Value; return 0;","SHP3029")]
    [InlineData("Leaf? x=new Leaf {Value=7}; Leaf? y=x; return x is null?0:1;","OWN2001")]
    [InlineData("Leaf? x=new Leaf {Value=7}; Leaf y=x??new Leaf(); return x is null?0:1;","OWN2001")]
    [InlineData("Leaf?[] x={new Leaf()}; Leaf y=x[0]??new Leaf(); return 0;","SHP3014")]
    [InlineData("int? x; return x.HasValue?1:0;","SHP2001")]
    [InlineData("int? x=null; return x??true?1:0;","SHP1004")]
    [InlineData("int x=7; return x??0;","SHP3029")]
    [InlineData("Span<int>? x=null; return 0;","SHP3029")]
    [InlineData("int? x=new int?(1,2); return 0;","SHP3029")]
    [InlineData("int? x=new int?(value:7); return 0;","SHP3029")]
    [InlineData("int? x=7; return x.Unwrap();","SHP3019")]
    [InlineData("Leaf? x=new Leaf(); ref Leaf? y=ref x; Leaf z=x??new Leaf(); return y is null?0:1;","OWN2002")]
    public void Invalid_or_unsafe_operations_are_rejected(string body,string code)
    {
        var compilation=FrontendTests.Compile(NullableCases.Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Fact]
    public void Nullable_layout_reuses_proved_niches_and_remains_distinct_from_option()
    {
        var compilation=FrontendTests.Compile(NullableCases.Source("int? x=7; bool? b=null; Leaf? n=null; return x.Value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var types=compilation.Lir!.LayoutTypes.OfType<VariantTypeSymbol>().Where(t=>t.IsNullable).ToArray();
        Assert.Equal(8,TargetLayout.Get(types.Single(t=>t.ValueType==TypeSymbol.Int)).Size);
        Assert.Equal(1,TargetLayout.Get(types.Single(t=>t.ValueType==TypeSymbol.Bool)).Size);
        Assert.Equal(8,TargetLayout.Get(types.Single(t=>t.ValueType is NamedTypeSymbol {Name:"Leaf"})).Size);
        Assert.All(types,t=>Assert.True(t.HasDefaultValue));
        var invalid=FrontendTests.Compile(NullableCases.Source("Sharpest.Option<int> x=Sharpest.Option<int>.Some(7); int? y=x; return 0;"));
        Assert.False(invalid.Success);
    }

    [Theory]
    [InlineData("static Leaf Bad(in Leaf? value)=>value??new Leaf();")]
    [InlineData("static Leaf Bad(ref Leaf? value)=>value??new Leaf();")]
    [InlineData("static void Bad(out Leaf? value){}")]
    [InlineData("static Leaf Bad(in Leaf? value)=>(Leaf)value;")]
    public void Borrowed_nullable_owners_cannot_be_consumed_or_left_uninitialized(string helper)
    {
        var compilation=FrontendTests.Compile(NullableCases.Source("return 0;",helper));
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nullable_strings_and_owned_structs_keep_move_semantics(bool optimize)
    {
        const string source="""
            struct Owner { public string Text; public int Tag; }
            static class Program {
                static int Main() {
                    string? missing=null;
                    string result=missing??"seven";
                    Owner? value=new Owner {Text=result,Tag=2};
                    Owner extracted=(Owner)value;
                    return extracted.Text.ByteLength+extracted.Tag;
                }
            }
            """;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(result.AllocationCount,result.DropCount);
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"owned.exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Extracting_null_panics(bool optimize)
    {
        var compilation=FrontendTests.Compile(NullableCases.Source("int? x=null; return x.Value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"null.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}

public static class NullableCases
{
    public static string Source(string body,string helpers="")=>"""
        using System;
        using System.Collections.Generic;
        class Leaf { public int Value; }
        struct Pair { public int X; public int Y; }
        readonly record struct Error(int Code,int Position);
        readonly record struct Maybe(int? Value,bool? Flag);
        enum Kind:byte { Zero,Seven=7 }
        class Holder { public int? Value; public Leaf? Item; }
        static class Program {
            static int Next(ref int n){n++;return n;}
            static int? Make(ref int n,bool present){n++;if(present)return 7;return null;}
            static int Read(in int? value)=>value??0;
            static int? Echo(int? value)=>value;
            static void Set(out int? value,bool present){if(present)value=7;else value=null;}
            static void Replace(ref int? value){value=7;}
        """+helpers+" public static int Main(){ "+body+" } }";

    public static IEnumerable<object[]> All()
    {
        yield return Case("null","int? x=null; return x.HasValue?0:7;",7);
        yield return Case("some","int? x=7; return x.Value;",7);
        yield return Case("default","int? x=default; return x is null?7:0;",7);
        yield return Case("default_type","return default(int?) is null?7:0;",7);
        yield return Case("new_null","var x=new int?(); return x==null?7:0;",7);
        yield return Case("new_value","var x=new int?(7); return x.Value;",7);
        yield return Case("cast_lift","var x=(int?)7; return (int)x;",7);
        yield return Case("null_comparison","int? x=7; int? y=null; return x!=null && null==y?7:0;",7);
        yield return Case("is_not_null","int? x=7; return x is not null && x is {}?7:0;",7);
        yield return Case("not_empty","int? x=null; return x is not {}?7:0;",7);
        yield return Case("coalesce_none","int? x=null; return x??7;",7);
        yield return Case("coalesce_some","int? x=7; return x??9;",7);
        yield return Case("coalesce_lazy","int n=0; int? x=7; int result=x??Next(ref n); return result+n;",7);
        yield return Case("coalesce_fallback","int n=6; int? x=null; return x??Next(ref n);",7);
        yield return Case("coalesce_source_once","int n=0; int x=Make(ref n,true)??Next(ref n); return x+n;",8);
        yield return Case("coalesce_nullable","int? x=null; int? y=7; int? z=x??y; return z.Value;",7);
        yield return Case("coalesce_null","int? x=7; int? y=x??null; return y.Value;",7);
        yield return Case("chain","int? x=null; int? y=null; return x??y??7;",7);
        yield return Case("conditional","bool yes=true; int? x=yes?7:null; return x.Value;",7);
        yield return Case("byte","byte? x=7; return x.Value;",7);
        yield return Case("char","char? x=(char)7; return x.Value;",7);
        yield return Case("bool","bool? x=true; bool? y=null; return x.Value && !y.HasValue?7:0;",7);
        yield return Case("enum","Kind? x=Kind.Seven; return (int)x.Value;",7);
        yield return Case("enum_zero","Kind? x=0; return x.HasValue && x.Value==Kind.Zero?7:0;",7);
        yield return Case("record","Error? e=new Error(3,4); return e.Value.Code+e.Value.Position;",7);
        yield return Case("target_record","Error? e=new(3,4); return e.Value.Code+e.Value.Position;",7);
        yield return Case("record_with","Error? e=new Error(3,4); Error p=e.Value with {Code=7}; return p.Code;",7);
        yield return Case("record_member","Maybe m=new(7,null); return m.Value.Value;",7);
        yield return Case("struct","Pair? p=new Pair {X=3,Y=4}; Pair a=p.Value; a.X=9; return p.Value.X+p.Value.Y;",7);
        yield return Case("field","Holder h=new(); h.Value=7; return h.Value??0;",7,1);
        yield return Case("array","int?[] a=new int?[2]; a[1]=7; return (a[0]??0)+(a[1]??0);",7,1);
        yield return Case("array_init","int?[] a={null,7}; return a[1].Value;",7,1);
        yield return Case("list","List<int?> a=new(2); a.Add(null); a.Add(7); return a[1]??0;",7,1);
        yield return Case("span","int?[] a={null,7}; Span<int?> b=a; b[0]=3; return b[1]??0;",7,1);
        yield return Case("foreach","int?[] a={null,3,4}; int n=0; foreach(var x in a)n+=x??0; return n;",7,1);
        yield return Case("pass_return","int? x=Echo(7); return Read(in x);",7);
        yield return Case("out","int? x; Set(out x,true); return x.Value;",7);
        yield return Case("out_none","int? x=7; Set(out x,false); return x??7;",7);
        yield return Case("ref","int? x=null; Replace(ref x); return x.Value;",7);
        yield return Case("switch_null","int? x=null; return x switch {null=>7, int y=>y};",7);
        yield return Case("switch_capture","int? x=7; return x switch {null=>0, {} y=>y};",7);
        yield return Case("switch_guard","int? x=7; return x switch {int y when y<3=>0,null=>0,int y=>y};",7);
        yield return Case("owned_none","Leaf? x=null; Leaf y=x??new Leaf {Value=7}; return y.Value;",7,1);
        yield return Case("owned_some","Leaf? x=new Leaf {Value=7}; Leaf y=x??new Leaf {Value=9}; return y.Value;",7,1);
        yield return Case("owned_cast","Leaf? x=new Leaf {Value=7}; Leaf y=(Leaf)x; return y.Value;",7,1);
        yield return Case("owned_check","Leaf? x=new Leaf {Value=7}; bool present=x is not null; Leaf y=x??new Leaf(); return present?y.Value:0;",7,1);
        yield return Case("owned_overwrite","Leaf? x=new Leaf {Value=1}; x=null; x=new Leaf {Value=7}; Leaf y=x??new Leaf(); return y.Value;",7,2);
        yield return Case("owned_switch","Leaf? x=new Leaf {Value=7}; return x switch {null=>0,Leaf y=>y.Value};",7,1);
        yield return Case("owned_nullable_chain","Leaf? x=null; Leaf? y=new Leaf {Value=7}; Leaf? z=x??y; Leaf v=z??new Leaf(); return v.Value;",7,1);
        yield return Case("owned_field","Holder h=new(){Item=new Leaf {Value=7}}; Leaf? x=h.Item; h.Item=null; Leaf y=x??new Leaf(); return y.Value;",7,2);
        yield return Case("owned_array_defaults","Leaf?[] a=new Leaf?[2]; a[1]=new Leaf {Value=7}; return a[0] is null?7:0;",7,2);
        yield return Case("owned_out","Leaf? x=new Leaf {Value=1}; SetLeaf(out x); Leaf y=x??new Leaf(); return y.Value;",7,2,"static void SetLeaf(out Leaf? x){x=new Leaf {Value=7};}");
        yield return Case("owned_ref_restore","Leaf? x=new Leaf {Value=7}; Leaf old=Take(ref x); return old.Value;",7,1,"static Leaf Take(ref Leaf? x){Leaf y=x??new Leaf(); x=null; return y;}");
        yield return Case("coalesce_target_new","Leaf? x=null; Leaf y=x??new(){Value=7}; return y.Value;",7,1);
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("Leaf? x=null; return x is null?7:0;"),[]);
        yield return (Source("Leaf? x=new Leaf {Value=7}; Leaf y=x??new Leaf {Value=9}; return y.Value;"),["a1:4","d1"]);
        yield return (Source("Leaf? x=null; Leaf y=x??new Leaf {Value=7}; return y.Value;"),["a1:4","d1"]);
        yield return (Source("Leaf? x=new Leaf {Value=1}; x=null; x=new Leaf {Value=7}; return 7;"),["a1:4","d1","a2:4","d2"]);
        yield return (Source("Leaf?[] a=new Leaf?[2]; a[1]=new Leaf {Value=7}; return 7;"),["a1:16","a2:4","d2","d1"]);
        yield return (Source("Leaf? x=new Leaf {Value=7}; return x switch {null=>0, Leaf y=>y.Value};"),["a1:4","d1"]);
        yield return (Source("Holder h=new(){Item=new Leaf {Value=7}}; return 7;"),["a1:16","a2:4","d2","d1"]);
        yield return (Source("Leaf? x=new Leaf {Value=7}; Leaf y=(Leaf)x; return y.Value;"),["a1:4","d1"]);
    }

    private static object[] Case(string name,string body,int expected,int allocations=0,string helpers="")=>[name,Source(body,helpers),expected,allocations];
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
}
