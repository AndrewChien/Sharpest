using System.Reflection;
using Xunit;

namespace Sharpest.Compiler.Tests;

public static class SpanRangeCases
{
    public static string Source(string body, string helpers = "") => """
        using System;
        readonly ref struct Row {
            readonly ReadOnlySpan<int> data;
            public Row(ReadOnlySpan<int> input,bool empty){data=empty?ReadOnlySpan<int>.Empty:input;}
            public ReadOnlySpan<int> Items()=>data;
        }
        static class Program {
            static ReadOnlySpan<int> Empty()=>ReadOnlySpan<int>.Empty;
            static Span<int> MutableEmpty()=>Span<int>.Empty;
            static ReadOnlySpan<int> Echo(ReadOnlySpan<int> input)=>input;
            static Span<int> EchoMutable(Span<int> input)=>input;
            static ReadOnlySpan<int> Choose(bool empty,ReadOnlySpan<int> input)=>empty?Empty():input;
            static Span<int> ChooseMutable(bool empty,Span<int> input)=>empty?MutableEmpty():input;
            static ReadOnlySpan<int> Recurse(int count){if(count==0)return Empty();return Recurse(count-1);}
            static ReadOnlySpan<int> Mixed(int count,ReadOnlySpan<int> input){if(count==0)return input;return count==1?Empty():Mixed(count-2,input);}
            static Row MakeEmpty()=>new(Empty(),true);
            static int Stamp(ref int order,int digit,int value){order=order*10+digit;return value;}
            static ReadOnlySpan<int> Touch(ReadOnlySpan<int> input,ref int order){order=order*10+1;return input;}
            static int Replace(ref int[] input){input=new int[]{8,9};return 0;}
        """ + helpers + " public static int Main(){" + body + "} }";

    public static IEnumerable<object[]> All()
    {
        yield return ["empty", "ReadOnlySpan<int> s=ReadOnlySpan<int>.Empty;return s.Length+7;", 0];
        yield return ["qualified", "var s=System.ReadOnlySpan<char>.Empty;return s.Length+7;", 0];
        yield return ["mutable", "var s=Span<byte>.Empty;var t=MutableEmpty();return s.Length+t.Length+7;", 0];
        yield return ["independent_mutable", "var s=MutableEmpty();var t=MutableEmpty();return s.Length+t.Length+7;", 0];
        yield return ["empty_copy", "var s=Empty();var t=s;return s.Length+t.Length+7;", 0];
        yield return ["empty_forward", "var s=Echo(Empty());return s.Length+7;", 0];
        yield return ["empty_mutable_forward", "var s=EchoMutable(MutableEmpty());return s.Length+7;", 0];
        yield return ["empty_recursive", "return Recurse(5).Length+7;", 0];
        yield return ["empty_local_return", "return Local().Length+7;", 0, "static ReadOnlySpan<int> Local(){var s=Empty();return s;}"];
        yield return ["empty_after_local_owner", "return Local().Length+7;", 1, "static ReadOnlySpan<int> Local(){int[] a={1};var s=Empty();return s;}"];
        yield return ["empty_ignored_owner", "return Local(new int[]{1}).Length+7;", 1, "static ReadOnlySpan<int> Local(int[] a)=>Empty();"];
        yield return ["empty_ignored_input", "int[] a={1};var s=Local(a);a[0]=7;return s.Length+a[0];", 1, "static ReadOnlySpan<int> Local(ReadOnlySpan<int> a)=>Empty();"];
        yield return ["empty_aggregate", "Row r=MakeEmpty();return r.Items().Length+7;", 0];
        yield return ["mixed_empty", "int[] a={7};var s=Choose(true,a);return s.Length+7;", 1];
        yield return ["mixed_owner", "int[] a={7};var s=Choose(false,a);return s[0];", 1];
        yield return ["mixed_recursive_empty", "int[] a={7};return Mixed(5,a).Length+7;", 1];
        yield return ["mixed_recursive_owner", "int[] a={7};return Mixed(4,a)[0];", 1];
        yield return ["mixed_mutable_empty", "int[] a={7};Span<int> s=a;var t=ChooseMutable(true,s);return t.Length+7;", 1];
        yield return ["mixed_mutable_write", "int[] a={1};Span<int> s=a;var t=ChooseMutable(false,s);t[0]=7;return t[0];", 1];
        yield return ["mixed_last_use", "int[] a={7};var s=Choose(false,a);int n=s[0];a[0]=9;return n;", 1];
        yield return ["range_both", "int[] a={1,7,2,3};ReadOnlySpan<int> s=a;var t=s[1..2];return t[0];", 1];
        yield return ["range_from_end", "int[] a={1,7,2};ReadOnlySpan<int> s=a;return s[1..^1][0];", 1];
        yield return ["range_both_from_end", "int[] a={1,7,2};ReadOnlySpan<int> s=a;return s[^2..^1][0];", 1];
        yield return ["range_to_end", "int[] a={1,7};ReadOnlySpan<int> s=a;return s[1..][0];", 1];
        yield return ["range_from_start", "int[] a={7,2};ReadOnlySpan<int> s=a;return s[..1][0];", 1];
        yield return ["range_full", "int[] a={7};ReadOnlySpan<int> s=a;return s[..][0];", 1];
        yield return ["range_parentheses", "int[] a={1,7,2};ReadOnlySpan<int> s=a;return s[(1..(^1))][0];", 1];
        yield return ["range_empty", "var s=Empty();return s[..].Length+s[^0..^0].Length+7;", 0];
        yield return ["range_endpoint_empty", "int[] a={1,2};ReadOnlySpan<int> s=a;return s[^0..].Length+7;", 1];
        yield return ["range_mutation", "int[] a={1,2,3};Span<int> s=a;var t=s[1..^1];t[^1]=7;return t[0];", 1];
        yield return ["range_char", "char[] a={'x','7','y'};ReadOnlySpan<char> s=a;return s[1..^1][^1]=='7'?7:0;", 1];
        yield return ["index_from_end", "int[] a={1,2,7};ReadOnlySpan<int> s=a;return s[^1];", 1];
        yield return ["index_first", "int[] a={7,2,3};ReadOnlySpan<int> s=a;return s[^3];", 1];
        yield return ["index_ref", "int[] a={1};Span<int> s=a;ref int x=ref s[^1];x=7;return x;", 1];
        yield return ["range_return", "int[] a={1,7,2};return Slice(a)[0];", 1, "static ReadOnlySpan<int> Slice(ReadOnlySpan<int> s)=>s[1..^1];"];
        yield return ["range_empty_return", "return Slice().Length+7;", 0, "static ReadOnlySpan<int> Slice()=>Empty()[..^0];"];
        yield return ["range_aggregate", "int[] a={1,7,2};Row r=new(a,false);return r.Items()[1..^1][0];", 1];
        yield return ["range_order", "int[] a={1,7,3,4};int order=0;var s=Touch(a,ref order)[Stamp(ref order,2,1)..Stamp(ref order,3,3)];return order==123&&s[0]==7&&s.Length==2?7:0;", 1];
        yield return ["range_order_from_end", "int[] a={1,7,3,4};int order=0;var s=Touch(a,ref order)[^Stamp(ref order,2,3)..^Stamp(ref order,3,1)];return order==123&&s[0]==7?7:0;", 1];
        yield return ["range_operand_snapshot", "int[] a={1,7,3,4};ReadOnlySpan<int> s=a;int i=1;var t=s[i..(i=3)];return t.Length==2&&t[0]==7?7:0;", 1];
        yield return ["index_order", "int[] a={1,7};int order=0;int n=Touch(a,ref order)[^Stamp(ref order,2,1)];return order==12?n:0;", 1];
        yield return ["range_byte_bound", "int[] a={1,7,2};ReadOnlySpan<int> s=a;byte n=1;return s[n..^n][0];", 1];
    }

    public static IEnumerable<object[]> Complete()=>All().Select(c=>new object[]{c[0],Source((string)c[1],c.Length>3?(string)c[3]:""),c[2]});
    public static IEnumerable<object[]> Native()=>Complete().SelectMany(c=>new[]{c.Append(false).ToArray(),c.Append(true).ToArray()});
    public static IEnumerable<object[]> Panics()
    {
        foreach(var expression in new[]{"s[^0]","s[^4]","s[^(-1)]","s[^(-2147483648)]","s[^2147483647]",
            "s[3..2].Length","s[4..].Length","s[..4].Length","s[-1..].Length","s[..-1].Length",
            "s[^4..].Length","s[..^4].Length","s[^(-1)..].Length","s[..^(-1)].Length",
            "s[^(-2147483648)..].Length","s[..^(-2147483648)].Length","s[2147483647..].Length","s[..2147483647].Length",
            "s[^0..^1].Length","s[1..^3].Length"})
            foreach(var optimize in new[]{false,true}) yield return [Source("int[] a={1,2,3};ReadOnlySpan<int> s=a;return "+expression+";"),optimize];
        foreach(var expression in new[]{"s[0]","s[^1]","s[..1].Length","s[1..].Length"})
            foreach(var optimize in new[]{false,true}) yield return [Source("var s=Empty();return "+expression+";"),optimize];
    }

    public static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        yield return (Source("return Echo(Empty()[..]).Length+7;"),[]);
        yield return (Source("int[] a={1,7,2};ReadOnlySpan<int> s=a;return s[1..^1][^1];"),["a1:12","d1"]);
        yield return (Source("int[] a={7};var s=Choose(false,a);int n=s[^1];a=new int[]{8};return n;"),["a1:4","a2:4","d1","d2"]);
    }
}

public sealed class SpanRangeTests
{
    [Theory]
    [MemberData(nameof(SpanRangeCases.Complete),MemberType=typeof(SpanRangeCases))]
    public void Empty_and_range_values_match_csharp(string name,string source,int allocations)
    {
        _=name;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [WindowsTheory]
    [MemberData(nameof(SpanRangeCases.Native),MemberType=typeof(SpanRangeCases))]
    public async Task Native_empty_and_range_values_match_reference(string name,string source,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [MemberData(nameof(SpanRangeCases.Panics),MemberType=typeof(SpanRangeCases))]
    public async Task Invalid_offsets_panic_before_memory_access(string source,bool optimize)
    {
        var error=Assert.Throws<TargetInvocationException>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.True(error.InnerException is ArgumentOutOfRangeException or IndexOutOfRangeException,error.ToString());
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"panic.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("int[] a={1};var s=Choose(true,a);a[0]=7;return s.Length;")]
    [InlineData("int[] a={1};var s=Choose(false,a);a=new int[]{7};return s.Length;")]
    [InlineData("int[] a={1};Span<int> s=a;var t=ChooseMutable(true,s);s[0]=7;return t.Length;")]
    [InlineData("int[] a={1,2,3};ReadOnlySpan<int> s=a;var t=s[..];a[0]=7;return t.Length;")]
    [InlineData("int[] a={1,2,3};ReadOnlySpan<int> s=a;return s[Replace(ref a)..].Length;")]
    [InlineData("int[] a={1,2,3};ReadOnlySpan<int> s=a;return s[..Replace(ref a)].Length;")]
    [InlineData("int[] a={1,2,3};ReadOnlySpan<int> s=a;return s[^Replace(ref a)];")]
    [InlineData("int[] a={1};ReadOnlySpan<int> s=a;var t=s[..];t[0]=7;return 0;")]
    [InlineData("int[] a={1};Span<int> s=a;var t=s[..];var u=s[..];return t[0]+u[0];")]
    [InlineData("int[] a={1};return a[..].Length;")]
    [InlineData("int[] a={1};return a[^1];")]
    [InlineData("return ReadOnlySpan<int>.Empty<char>.Length;")]
    [InlineData("return Span<int>.Empty<int,char>.Length;")]
    [InlineData("return System.ReadOnlySpan<int>.Empty<int>.Length;")]
    [InlineData("var s=Empty();s=Empty();return 0;")]
    [InlineData("ReadOnlySpan<int> s=default;return s.Length;")]
    [InlineData("var s=Empty();System.Range r=..;return s[r].Length;")]
    [InlineData("var s=Empty();System.Index i=^1;return s[i];")]
    public void Invalid_permissions_and_unsupported_index_forms_are_rejected(string body)=>Reject(SpanRangeCases.Source(body));

    [Theory]
    [InlineData("static ReadOnlySpan<int> Bad(bool b){int[] a={1};return b?Empty():a;}")]
    [InlineData("static ReadOnlySpan<int> Bad(bool b){int[] a={1};return b?a:Empty();}")]
    [InlineData("static ReadOnlySpan<int> Bad(){int[] a={1};return Choose(true,a);}")]
    [InlineData("static ReadOnlySpan<int> Bad(){int[] a={1};return a.AsSpan()[..0];}")]
    [InlineData("static ReadOnlySpan<int> Bad(bool b)=>b?Empty():new int[]{1};")]
    [InlineData("static ReadOnlySpan<int> Bad()=>Bad();")]
    [InlineData("static ReadOnlySpan<int> Bad(bool b)=>b?Empty():Other();static ReadOnlySpan<int> Other(){int[] a={1};return a;}")]
    [InlineData("static Row Bad(bool b){int[] a={1};return b?MakeEmpty():new Row(a,false);}")]
    public void Empty_branch_cannot_hide_local_or_temporary_escapes(string helper)=>Reject(SpanRangeCases.Source("return 0;",helper));

    [Theory]
    [InlineData("-1")]
    [InlineData("^(-1)")]
    [InlineData("2147483647")]
    public void Invalid_first_endpoint_still_evaluates_second_endpoint(string start)
    {
        var source=SpanRangeCases.Source("int[] a={1,2,3};ReadOnlySpan<int> s=a;return s["+start+"..Divide(0)].Length;",
            "static int Divide(int value)=>1/value;");
        var error=Assert.Throws<TargetInvocationException>(()=>CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>(error.InnerException);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Contains("除数为零",Assert.Throws<SharpestPanicException>(()=>compilation.Interpret()).Message);
    }

    [Fact]
    public void Static_provenance_has_no_runtime_storage()
    {
        var compilation=FrontendTests.Compile(SpanRangeCases.Source("return Echo(Empty()[..]).Length+7;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var empty=Assert.Single(compilation.Hir!.Functions,f=>f.Symbol.Name=="Empty");
        Assert.True(Assert.Single(empty.Symbol.BorrowReturnSources).IsStatic);
        var ir=compilation.EmitLlvm().Replace("\r\n","\n");
        foreach(var function in compilation.Lir!.Functions)
        {
            var text=ir.Split("; "+function.Symbol.FullName+"\n",StringSplitOptions.None)[1].Split("\n}",StringSplitOptions.None)[0];
            foreach(var slot in function.Slots.Where(s=>s.IsStaticBorrowRoot))
                Assert.DoesNotContain($"%v{slot.Id} = alloca",text);
        }
    }

    private static void Reject(string source)
    {
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.DoesNotContain(compilation.Diagnostics,d=>d.Code=="SHP0001");
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }
}
