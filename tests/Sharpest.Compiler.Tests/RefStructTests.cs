using Xunit;

namespace Sharpest.Compiler.Tests;

public static class RefStructCases
{
    public static string Source(string body, string helpers = "") => """
        using System;
        readonly ref struct Pair {
            public readonly ReadOnlySpan<int> Left;
            public ReadOnlySpan<int> Right {get;}
            public int Tag {get;}
            public Pair(ReadOnlySpan<int> left,ReadOnlySpan<int> right,int tag){Left=left;Right=right;Tag=tag;}
            public int Sum()=>Left[0]+Right[0]+Tag;
            public int Count=>Left.Length+Right.Length;
            public int this[int index]=>Left[index];
            public ReadOnlySpan<int> Select(bool left)=>left?Left:Right;
        }
        static class Program {
            static Pair Make(ReadOnlySpan<int> left,ReadOnlySpan<int> right,int tag)=>new(left,right,tag);
            static Pair Echo(Pair value)=>value;
            static ReadOnlySpan<int> First(Pair value)=>value.Left;
            static Pair Choose(bool first,Pair a,Pair b)=>first?a:b;
            static Pair Recurse(Pair value,int count){if(count==0)return value;return Recurse(value,count-1);}
            static int Read(Pair value)=>value.Sum();
        """ + helpers + " public static int Main(){" + body + "} }";

    private static object[] Case(string name,string body,int allocations=2,string helpers="")=>[name,Source(body,helpers),allocations];
    public static IEnumerable<object[]> All()
    {
        yield return Case("constructor","int[] a={1};int[] b={2};Pair p=new(a,b,4);return p.Sum();");
        yield return Case("copy","int[] a={1};int[] b={2};Pair p=new(a,b,4);Pair q=p;return p.Sum()==q.Sum()?7:0;");
        yield return Case("by_value","int[] a={1};int[] b={2};Pair p=new(a,b,4);return Read(p);");
        yield return Case("factory","int[] a={1};int[] b={2};Pair p=Make(a,b,4);return p.Sum();");
        yield return Case("forward","int[] a={1};int[] b={2};Pair p=Echo(Make(a,b,4));return p.Sum();");
        yield return Case("return_field","int[] a={7};int[] b={2};Pair p=new(a,b,4);var s=First(p);return s[0];");
        yield return Case("return_receiver_true","int[] a={7};int[] b={2};Pair p=new(a,b,4);var s=p.Select(true);return s[0];");
        yield return Case("return_receiver_false","int[] a={1};int[] b={7};Pair p=new(a,b,4);return p.Select(false)[0];");
        yield return Case("readonly_copy","int[] a={7};int[] b={2};Pair p=new(a,b,4);var s=p.Left;var t=s;return t[0];");
        yield return Case("slice","int[] a={1,7};int[] b={2};Pair p=new(a,b,4);var s=p.Left.Slice(1);return s[0];");
        yield return Case("indexer","int[] a={1,7};int[] b={2};Pair p=new(a,b,4);return p[1];");
        yield return Case("getter","int[] a={1,2,3};int[] b={1,2,3,4};Pair p=new(a,b,0);return p.Count;");
        yield return Case("same_owner","int[] a={1,2};ReadOnlySpan<int> s=a;Pair p=new(s,s.Slice(1),4);return p.Sum();",1);
        yield return Case("temporary_aggregate","int[] a={1};int[] b={2};return new Pair(a,b,4).Sum();");
        yield return Case("temporary_receiver_return","int[] a={7};int[] b={2};var s=new Pair(a,b,0).Select(true);return s[0];");
        yield return Case("last_use","int[] a={1};int[] b={2};Pair p=new(a,b,4);int n=p.Sum();a=new int[]{8};b=new int[]{9};return n;",4);
        yield return Case("last_copy_use","int[] a={1};int[] b={2};Pair p=new(a,b,4);Pair q=p;int n=q.Sum();a=new int[]{8};return n;",3);
        yield return Case("last_slice_use","int[] a={7};int[] b={2};Pair p=new(a,b,4);var s=p.Select(true);int n=s[0];a=new int[]{8};return n;",3);
        yield return Case("scope_copy","int[] a={1};int[] b={2};Pair p=new(a,b,4);{Pair q=p;int x=q.Sum();}return p.Sum();");
        yield return Case("branch_true","int[] a={1};int[] b={2};Pair p=new(a,b,4);Pair q=new(b,a,4);Pair r=Choose(true,p,q);return r.Sum();");
        yield return Case("branch_false","int[] a={1};int[] b={2};Pair p=new(a,b,4);Pair q=new(b,a,4);Pair r=false?p:q;return r.Sum();");
        yield return Case("recursive","int[] a={1};int[] b={2};Pair p=new(a,b,4);return Recurse(p,3).Sum();");
        yield return Case("loop","int[] a={1};int[] b={2};int n=0;for(int i=0;i<3;i++){Pair p=new(a,b,4);n+=p.Sum();}return n==21?7:0;");
        yield return Case("empty","int[] a=new int[0];int[] b=new int[0];Pair p=new(a,b,7);return p.Count+p.Tag;",0);
        yield return Case("constructor_branch","int[] a={7};Branch p=new(a,true);return p.Read();",1);
        yield return Case("constructor_second_branch","int[] a={0,7};Branch p=new(a,false);return p.Read();",1);
        yield return Case("constructor_repeated_assignment","int[] a={1,7};Twice p=new(a);return p.Read();",1);
        yield return Case("nonborrowed_parameter_cleanup","int[] a={7};WithOwner p=new(a,new int[]{1});return p.Read();",2);
        yield return Case("char_ranges","char[] a={'7'};int[] b={0};CharRow p=new(a,b,7);return p.Read();");
        yield return Case("mutable_input_readonly_output","int[] a={7};Span<int> s=a;Branch p=new(s,true);return p.Read();",1);
        yield return Case("argument_snapshot_this","int[] a={1};ArgumentOrder value=new(a);return value.ThisNumber;",1);
        yield return Case("argument_snapshot_copy","int[] a={1};ArgumentOrder value=new(a);return value.CopyNumber;",1);
        yield return Case("argument_snapshot_two","int[] a={1};ArgumentOrder value=new(a);return value.PairNumber;",1);
        yield return Case("copy_independent_storage","int[] a={7};int[] b={2};Pair p=new(a,b,4);Pair q=p;var s=q.Select(true);return s[0];");
    }
    public const string ExtraTypes="""
        readonly ref struct ArgumentOrder {
            readonly ReadOnlySpan<int> items;
            public int Number{get;}
            public int ThisNumber{get;}
            public int CopyNumber{get;}
            public int PairNumber{get;}
            public ArgumentOrder(ReadOnlySpan<int> input){
                items=input;Number=7;ThisNumber=0;CopyNumber=0;PairNumber=0;
                ThisNumber=Capture(this,Number=8);
                Number=7;
                ArgumentOrder copy=this;
                CopyNumber=Capture(copy,Number=9);
                Number=7;
                PairNumber=CaptureTwo(this,this,Number=10);
                Number=7;
            }
            static int Capture(ArgumentOrder snapshot,int next)=>snapshot.Number;
            static int CaptureTwo(ArgumentOrder a,ArgumentOrder b,int next)=>a.Number==7&&b.Number==7?7:0;
        }
        readonly ref struct Branch {
            readonly ReadOnlySpan<int> value;
            public Branch(ReadOnlySpan<int> input,bool first){if(first){value=input;return;}value=input.Slice(1);}
            public int Read()=>value[0];
        }
        readonly ref struct Twice {
            readonly ReadOnlySpan<int> value;
            public Twice(ReadOnlySpan<int> input){value=input;value=input.Slice(1);}
            public int Read()=>value[0];
        }
        readonly ref struct WithOwner {
            readonly ReadOnlySpan<int> value;
            public WithOwner(ReadOnlySpan<int> input,int[] unused){value=input;}
            public int Read()=>value[0];
        }
        readonly ref struct CharRow {
            readonly ReadOnlySpan<char> line;
            readonly ReadOnlySpan<int> ranges;
            public int RecordIndex{get;}
            public CharRow(ReadOnlySpan<char> line,ReadOnlySpan<int> ranges,int index){this.line=line;this.ranges=ranges;RecordIndex=index;}
            public int Read()=>line[ranges[0]]=='7'?RecordIndex:0;
        }
        """;
    public static string Complete(string source)=>source.Replace("static class Program",ExtraTypes+" static class Program");
    public static IEnumerable<object[]> Native()=>All().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Complete(Source("int[] a={1};ArgumentOrder value=new(a);return value.PairNumber;")),["a1:4","d1"]);
        yield return (Source("int[] a={1};int[] b={2};Pair p=new(a,b,4);return Echo(p).Sum();"),["a1:4","a2:4","d2","d1"]);
        yield return (Source("int[] a={7};int[] b={2};Pair p=new(a,b,4);var s=p.Select(true);int n=s[0];a=new int[]{8};return n;"),["a1:4","a2:4","a3:4","d1","d2","d3"]);
    }
}

public sealed class RefStructTests
{
    [Theory]
    [MemberData(nameof(RefStructCases.All),MemberType=typeof(RefStructCases))]
    public void Readonly_ref_structs_match_csharp_and_reference(string name,string source,int allocations)
    {
        _=name;source=RefStructCases.Complete(source);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(RefStructCases.Native),MemberType=typeof(RefStructCases))]
    public async Task Native_readonly_ref_structs_match_the_reference(string name,string source,int allocations,bool optimize)
    {
        _=allocations;var compilation=FrontendTests.Compile(RefStructCases.Complete(source));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Fact]
    public void Borrowed_aggregate_layout_has_only_declared_fields()
    {
        var compilation=FrontendTests.Compile(RefStructCases.Source("return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var type=Assert.Single(compilation.Hir!.Types,t=>t.Name=="Pair");
        var layout=TargetLayout.Get(type);
        Assert.True(type.IsRefLike);
        Assert.True(type.IsCopy);
        Assert.False(type.HasDefaultValue);
        Assert.Equal(40,layout.Size);
        Assert.Equal(8,layout.Alignment);
        Assert.Equal(new[]{0,16,32},layout.Fields.Select(f=>f.Offset));
    }

    [Theory]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);a=new int[]{8};return p.Sum();")]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);b=new int[]{8};return p.Sum();")]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);Pair q=p;a[0]=8;return q.Sum();")]
    [InlineData("int[] a={1};int[] b={2};Pair p=Make(a,b,4);b[0]=8;return p.Sum();")]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);var s=p.Select(true);b=new int[]{8};return s[0];")]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);var s=p.Right;a=new int[]{8};return s[0];")]
    [InlineData("Pair p=new(new int[]{1},new int[]{2},4);return p.Sum();")]
    [InlineData("int[] a={1};Pair p=new(a,new int[]{2},4);return p.Sum();")]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);Pair q=new(b,a,4);Pair r=true?p:q;a=new int[]{8};return r.Sum();")]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);Pair q=p;p=q;return 0;")]
    [InlineData("int[] a={1};int[] b={2};Pair p=new(a,b,4);p.Left=a;return 0;")]
    [InlineData("Pair p=default;return 0;")]
    [InlineData("Pair p;return 0;")]
    [InlineData("Pair p=new();return 0;")]
    [InlineData("int[] a={1};Pair p=new(a,a,0){Tag=7};return 0;")]
    [InlineData("int[] a={1};Pair p=new(a,a,0);ref readonly Pair q=ref p;return 0;")]
    [InlineData("int[] a={1};Pair p=new(a,a,0);Pair[] q=new Pair[0];return 0;")]
    [InlineData("int[] a={1};Pair p=new(a,a,0);Option<Pair> q=Option<Pair>.Some(p);return 0;")]
    [InlineData("int[] a={1};Pair p=new(a,a,0);Pair? q=p;return 0;")]
    [InlineData("int[] a={1};Pair p=new(a,a,0);var q=0 switch{_=>p};return 0;")]
    public void Invalid_lifetimes_and_storage_are_rejected(string body)=>Reject(RefStructCases.Source(body));

    [Theory]
    [InlineData("ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v){x=v;}}")]
    [InlineData("readonly ref struct R {readonly Span<int> x;public R(Span<int> v){x=v;}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;readonly int[] y;public R(ReadOnlySpan<int> v){x=v;y=new int[0];}}")]
    [InlineData("readonly ref struct R {readonly int x;public R(int v){x=v;}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(int n){int[] a={1};x=a;}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v){int[] a={1};x=a;}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v,bool b){int[] a={1};x=b?v:a;}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v,bool b){if(b)x=v;}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v){int[] a={1};Pair @this=new(a,a,0);x=@this.Left;}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v){x=v;}static System.Collections.Generic.List<R> Bad()=>new();}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v){x=v;}static Result<int,R> Bad()=>default;}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v){this=new R(v);}}")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;public R(ReadOnlySpan<int> v){ReadOnlySpan<int> t=(x=v);}}")]
    [InlineData("struct Holder {public Pair Value;}")]
    [InlineData("class Holder {public Pair Value;}")]
    [InlineData("readonly record struct Holder(Pair Value);")]
    [InlineData("readonly ref struct R {readonly ReadOnlySpan<int> x;readonly Pair y;public R(ReadOnlySpan<int> v,Pair p){x=v;y=p;}}")]
    public void Invalid_types_and_constructors_are_checked_when_unused(string declarations)=>Reject(RefStructCases.Source("return 0;").Replace("static class Program",declarations+" static class Program"));

    [Theory]
    [InlineData("static Pair Bad(){int[] a={1};return new Pair(a,a,0);}")]
    [InlineData("static Pair Bad(int[] a)=>new Pair(a,a,0);")]
    [InlineData("static ReadOnlySpan<int> Bad(){int[] a={1};Pair p=new(a,a,0);return p.Left;}")]
    [InlineData("static ref readonly int Bad(Pair p)=>ref p.Left[0];")]
    [InlineData("static ref readonly int Bad(Pair p)=>ref p.Tag;")]
    [InlineData("static ref readonly Pair Bad(in Pair p)=>ref p;")]
    [InlineData("static void Bad(in Pair p){}")]
    [InlineData("static void Bad(ref Pair p){}")]
    [InlineData("static void Bad(out Pair p){p=default;}")]
    public void Unsupported_escapes_and_handle_references_are_rejected(string helper)=>Reject(RefStructCases.Source("return 0;",helper));

    private static void Reject(string source)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
        Assert.DoesNotContain(compilation.Diagnostics,d=>d.Code=="SHP0001");
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }
}
