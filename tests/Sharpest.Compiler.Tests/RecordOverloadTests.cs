using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RecordOverloadTests
{
    private static string Source(string types, string body, string helpers = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{static int Main(){" + body + "}" + helpers + "}";
    private static object[] Case(string name, string types, string body = "R item=new(3);return item.Pick(4);", string helpers = "", int allocations = 0) =>
        [name, Source(types, body, helpers), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("instance", "readonly record struct R(int Value){public int Pick(bool n)=>0;public int Pick(int n)=>Value+n;}");
        yield return Case("static", "readonly record struct R(int Value){public static int Pick(bool n)=>0;public static int Pick(int n)=>n;}", "return R.Pick(7);");
        yield return Case("mixed", "readonly record struct R(int Value){public static int Pick(bool n)=>0;public int Pick(int n)=>Value+n;}");
        yield return Case("implicit_private", "readonly record struct R(int Value){int Pick(bool n)=>0;int Pick(int n)=>Value+n;public int Read()=>Pick(4);}", "R item=new(3);return item.Read();");
        yield return Case("readonly_input", "readonly record struct R(int Value){public int Pick(bool n)=>0;public int Pick(int n)=>Value+n;}", "R item=new(3);return Read(in item);", "static int Read(in R item)=>item.Pick(4);");
        yield return Case("optional", "readonly record struct R(int Value){const int Extra=4;public int Pick(bool n)=>0;public int Pick(int n,int extra=Extra)=>n+extra;}", "R item=new(0);return item.Pick(3);");
        yield return Case("named_order", "readonly record struct R(int Value){public int Pick(bool first,bool second)=>0;public int Pick(int first,int second)=>first*10+second;}", "R item=new(0);int trace=0;int result=item.Pick(second:Mark(ref trace,2),first:Mark(ref trace,1));return trace==21&&result==12?7:0;", "static int Mark(ref int trace,int n){trace=trace*10+n;return n;}");
        yield return Case("value_and_in", "readonly record struct R(int Value){public int Pick(int n)=>7;public int Pick(in int n)=>3;}", "R item=new(0);int n=1;return item.Pick(n)==7&&item.Pick(in n)==3?7:0;");
        yield return Case("out", "readonly record struct R(int Value){public void Pick(out int n){n=7;}public void Pick(out bool n){n=false;}}", "R item=new(0);item.Pick(out int n);return n;");
        yield return Case("owned_argument", "readonly record struct R(int Value){public int Pick(int n)=>0;public int Pick(Leaf n)=>n.Value;}", "R item=new(0);Leaf child=new(){Value=7};return item.Pick(child);", allocations: 1);
        yield return Case("owned_receiver", "readonly record struct R(Leaf Child){public int Pick(bool n)=>0;public int Pick(int n)=>Child.Value+n;}", "R item=new(new(){Value=3});int result=item.Pick(4);return item.Child.Value==3?result:0;", allocations: 1);
        yield return Case("view_return", "readonly record struct R{public static ReadOnlySpan<int> Pick(bool n)=>ReadOnlySpan<int>.Empty;public static ReadOnlySpan<int> Pick(ReadOnlySpan<int> n)=>n;}", "int[] values=[7];ReadOnlySpan<int> view=R.Pick(values);return view[0];", allocations: 1);
        yield return Case("ref_return", "readonly record struct R{public static int Pick(int n)=>0;public static ref int Pick(ref int n)=>ref n;}", "int value=3;ref int alias=ref R.Pick(ref value);alias+=4;return value;");
        yield return Case("generic_method", "readonly record struct R(int Value){public int Pick<T>(T n)=>3;public int Pick(int n)=>7;}", "R item=new(0);return item.Pick(1)==7&&item.Pick(true)==3&&item.Pick<int>(1)==3?7:0;");
        yield return Case("generic_arity", "readonly record struct R{public int Pick<T>(T n)=>7;public int Pick<T>(T n,int extra=0)=>0;}", "R item=new();return item.Pick(true);");
        yield return Case("generic_owner", "readonly record struct R<T>(T Value){public int Pick(T n)=>3;public int Pick(int n)=>7;public int Read(T n)=>Pick(n);}", "R<int> item=new(0);return item.Pick(1)==7&&item.Read(1)==3?7:0;");
        yield return Case("generic_method_group", "readonly record struct R<T>(T Value){public static int Pick(T n)=>3;public static int Pick(int n)=>7;public static int Read(T n){Func<T,int> map=Pick;return map(n);}}", "Func<int,int> map=R<int>.Pick;return map(1)==7&&R<int>.Read(1)==3?7:0;");
        yield return Case("static_method_group", "readonly record struct R{public static int Pick(bool n)=>0;public static int Pick(int n)=>n;}", "Func<int,int> map=R.Pick;return map(7);");
        yield return Case("interface", "interface I{int Pick(int n);int Pick(bool n);}readonly record struct R(int Value):I{public int Pick(bool x)=>0;public int Pick(int x)=>Value+x;}", "R item=new(3);return Read(item);", "static int Read<T>(T item)where T:unmanaged,I=>item.Pick(4);");
        yield return Case("equals", "readonly record struct R(int Value){public bool Equals(bool other)=>false;}", "R item=new(7),other=new(7);return item.Equals(other)&&!item.Equals(true)&&item==other?7:0;");
        yield return Case("generic_equals", "readonly record struct R(int Value){public bool Equals<T>(T other)=>false;}", "R item=new(7),other=new(7);return item.Equals(other)&&!item.Equals<R>(other)&&item==other?7:0;");
        yield return Case("hash", "readonly record struct R(int Value){public int GetHashCode(int extra)=>extra;}", "R item=new(3),other=new(3);return item.GetHashCode()==other.GetHashCode()?item.GetHashCode(7):0;");
        yield return Case("static_synthetic_group", "readonly record struct R(int Value){public static int Equals(int other)=>other;}", "Func<int,int> map=R.Equals;R item=new(3),other=new(3);return item.Equals(other)?map(7):0;");
        yield return Case("deconstruct_arity", "readonly record struct R(int X,int Y){public void Deconstruct(out int a,out int b,out int c){a=X;b=Y;c=0;}}", "R item=new(3,4);var(a,b)=item;var(x,y,z)=item;return a+b==7&&x+y+z==7?7:0;");
        yield return Case("deconstruct_explicit_types", "readonly record struct R(int X,int Y){public void Deconstruct(out bool a,out bool b){a=true;b=false;}}", "R item=new(3,4);item.Deconstruct(out int a,out int b);item.Deconstruct(out bool x,out bool y);return x&&!y?a+b:0;");
        yield return Case("deconstruct_pattern", "readonly record struct R(int X,int Y){public void Deconstruct(out int a,out int b,out int c){a=X;b=Y;c=0;}}", "R item=new(3,4);return item is(3,4)&&item is(3,4,0)?7:0;");
        yield return Case("generic_synthetic_specificity", "readonly record struct R<T>(T Value,int Tag)where T:unmanaged{public void Deconstruct(out int a,out int b){a=7;b=0;}}", "R<int> item=new(1,2);var(a,b)=item;return a+b;");
        yield return Case("generic_synthetic_template", "readonly record struct R<T>(T Value,int Tag)where T:unmanaged{public void Deconstruct(out T a,out int b,out int c){a=Value;b=Tag;c=0;}public int Read(){var(a,b)=this;return b;}}", "R<int> item=new(1,7);return item.Read();");
        yield return Case("interface_synthetic", "interface I{bool Equals(R other);int GetHashCode();void Deconstruct(out int first,out int second);}readonly record struct R(int X,int Y):I{public bool Equals(bool other)=>false;public int GetHashCode(int extra)=>extra;public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "R item=new(3,4);return Read(item,item);", "static int Read<T>(T item,R other)where T:unmanaged,I{var(a,b)=item;return item.Equals(other)&&item.GetHashCode()==other.GetHashCode()?a+b:0;}");
        yield return Case("tostring", "readonly record struct R(int Value){public string ToString(int value)=>$\"{value}\";public override string ToString()=>$\"{Value}\";}", "R item=new(7);string a=item.ToString();string b=item.ToString(7);return a==b?7:0;", allocations: 2);
        yield return Case("owned_synthetic", "readonly record struct R(string Text){public bool Equals(bool other)=>false;public int GetHashCode(int extra)=>extra;}", "R item=new($\"{7}\"),other=new($\"{7}\");return item.Equals(other)&&item==other&&item.GetHashCode()==other.GetHashCode()&&item.Text==other.Text?item.GetHashCode(7):0;", allocations: 2);
        yield return Case("owned_custom_deconstruct", "readonly record struct R(Leaf Child){public void Deconstruct(out int a,out int b){a=Child.Value;b=4;}public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "R item=new(new(){Value=3});var(a,b)=item;return a+b;", allocations: 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Record_overloads_match_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("readonly record struct R(int Value){public int Pick(int n)=>0;public bool Pick(int n)=>true;}", "return 0;", "SHP1003")]
    [InlineData("readonly record struct R(int Value){public int Pick<T>(T n)=>0;public int Pick<U>(U n)=>0;}", "return 0;", "SHP1003")]
    [InlineData("readonly record struct R(int Pick){public int Pick(int n)=>0;public int Pick(bool n)=>0;}", "return 0;", "SHP1003")]
    [InlineData("readonly record struct R(int Value){const int Pick=0;public int Pick(int n)=>0;public int Pick(bool n)=>0;}", "return 0;", "SHP1003")]
    [InlineData("readonly record struct R(int Value){public int Pick(int n)=>0;public int Pick(bool n)=>0;enum Pick{One}}", "return 0;", "SHP1003")]
    [InlineData("readonly record struct R(int Value){public int Pick(int n)=>0;public int Pick(bool n)=>0;}", "R item=new(0);return item.Pick(\"x\");", "SHP1004")]
    [InlineData("readonly record struct R(int Value){public int Pick(byte a,int b)=>0;public int Pick(int a,byte b)=>0;}", "R item=new(0);return item.Pick(1,1);", "SHP3063")]
    [InlineData("readonly record struct R(int Value){private int Pick(int n)=>0;public int Pick(bool n)=>0;}", "R item=new(0);return item.Pick(1);", "SHP1004")]
    [InlineData("readonly record struct R(int Value){public int Pick(Leaf n)=>n.Value;public int Pick(int n)=>0;}", "R item=new(0);Leaf child=new();item.Pick(child);return child.Value;", "OWN2001")]
    [InlineData("readonly record struct R<T>(T Value){public int Pick(T n){int missing;return missing;}public int Pick(int n)=>0;}", "return 0;", "SHP2001")]
    [InlineData("readonly record struct R(Leaf Child){public int Pick(int n){Child.Value=n;return 0;}public int Pick(bool n)=>0;}", "return 0;", "SHP3006")]
    [InlineData("readonly record struct R(int X,int Y){public void Deconstruct(out bool a,out bool b){a=false;b=false;}}", "R item=new(3,4);var(a,b)=item;return 0;", "SHP3063")]
    [InlineData("readonly record struct R(int Value){public int ToString(int n)=>n;}", "R item=new(0);item.ToString();return 0;", "SHP1004")]
    public void Invalid_calls_signatures_and_lifetimes_are_rejected(string types, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("public bool Equals(R other)=>true;")]
    [InlineData("public int GetHashCode()=>7;")]
    [InlineData("public static int GetHashCode()=>7;")]
    [InlineData("public string ToString()=>\"7\";")]
    [InlineData("public void Deconstruct(out int value){value=7;}")]
    public void Replacing_a_synthesized_signature_remains_explicitly_rejected(string method)
    {
        var compilation = FrontendTests.Compile(Source("readonly record struct R(int Value){" + method + "}", "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1003");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "generic_synthetic_specificity" or "owned_synthetic")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_record_overloads_execute(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Fact]
    public void Synthesized_and_user_overloads_have_distinct_direct_targets()
    {
        var compilation = FrontendTests.Compile(Source("readonly record struct R(int X,int Y){public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}public bool Equals(bool other)=>false;}",
            "R item=new(3,4),other=new(3,4);var(a,b)=item;item.Deconstruct(out var x,out var y,out var z);return item.Equals(other)&&!item.Equals(true)?a+b:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var members = compilation.Lir!.Functions.Where(f => f.Symbol.Container == "R" && f.Symbol.SourceName is "Equals" or "Deconstruct").ToArray();
        Assert.Equal(4, members.Length);
        Assert.All(members, member => Assert.True(member.Symbol.IsOverloaded));
        Assert.Equal(4, members.Select(member => member.Symbol.FullName).Distinct().Count());
        var calls = compilation.Lir.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirCall>().ToArray();
        Assert.All(members, member => Assert.Contains(calls, call => ReferenceEquals(call.Function, member.Symbol)));
        Assert.DoesNotContain(compilation.Hir!.Functions, f => f.Symbol.Id < 0);
        compilation.EmitLlvm();
    }
}
