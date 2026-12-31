using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class RecordDeconstructTests
{
    private const string Members = "public void Deconstruct(out int first,out int second){first=X+2;second=Y+2;}";
    private const string Point = "readonly record struct R(int X,int Y){" + Members + "}";
    private static string Source(string types, string body, string helpers = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{static int Main(){" + body + "}" + helpers + "}";
    private static object[] Case(string name, string types = Point, string body = "R item=new(1,2);var(a,b)=item;return a+b;", string helpers = "", int allocations = 0) =>
        [name, Source(types, body, helpers), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("explicit", body: "R item=new(1,2);item.Deconstruct(out var a,out var b);return a+b;");
        yield return Case("declaration");
        yield return Case("typed_declaration", body: "R item=new(1,2);(int a,int b)=item;return a+b;");
        yield return Case("assignment", body: "R item=new(1,2);int a=0,b=0;(a,b)=item;return a+b;");
        yield return Case("mixed", body: "R item=new(1,2);int a=0;(a,int b)=item;return a+b;");
        yield return Case("nested", Point + "readonly record struct Outer(R Value,int Tag);", "Outer item=new(new(1,2),0);var((a,b),tag)=item;return a+b+tag;");
        yield return Case("foreach", body: "R[] items=[new(1,2)];int sum=0;foreach(var(a,b)in items)sum+=a+b;return sum;", allocations: 1);
        yield return Case("named_pattern", body: "R item=new(1,2);return item is(first:3,second:4)?7:0;");
        yield return Case("typed_named_pattern", body: "R item=new(1,2);return item is R(first:var a,second:var b)?a+b:0;");
        yield return Case("switch_expression", body: "R item=new(1,2);return item switch{(first:var a,second:var b)=>a+b};");
        yield return Case("switch_statement", body: "R item=new(1,2);switch(item){case(first:3,second:4):return 7;default:return 0;}");
        yield return Case("overload_arity", "readonly record struct R(int X,int Y){public void Deconstruct(out int a,out int b,out int c){a=0;b=3;c=4;}" + Members + "}", "R item=new(1,2);var(a,b)=item;var(x,y,z)=item;return a+b==7&&x+y+z==7?7:0;");
        yield return Case("private_other_shape", "readonly record struct R(int X,int Y){private void Deconstruct(out bool a,out bool b){a=false;b=false;}" + Members + "}");
        yield return Case("generic_not_replacement", "readonly record struct R(int X,int Y){public void Deconstruct<T>(out int a,out int b){a=0;b=0;}}", "R item=new(3,4);var(a,b)=item;return a+b;");
        yield return Case("value_parameters_not_replacement", "readonly record struct R(int X,int Y){public int Deconstruct(int a,int b)=>a+b;}", "R item=new(1,2);var(a,b)=item;return a+b==3?item.Deconstruct(3,4):0;");
        yield return Case("generic_owner", "readonly record struct R<T>(T Value,int Tag)where T:unmanaged{public void Deconstruct(out T first,out int second){first=Value;second=Tag+4;}}", "R<int> item=new(3,0);var(a,b)=item;return a+b;");
        yield return Case("late_generic_owner", "readonly record struct R<T>(T Value,int Tag)where T:unmanaged{public void Deconstruct(out T first,out int second){first=Value;second=Tag+4;}}", "return Read(Make(3));", "static R<T> Make<T>(T value)where T:unmanaged=>new(value,0);static int Read<T>(R<T> item)where T:unmanaged{var(a,b)=item;return b+3;}");
        yield return Case("generic_signature_collapse", "readonly record struct R<T>(T Value,int Tag)where T:unmanaged{public void Deconstruct(out int a,out int b){a=7;b=0;}}", "R<int> item=new(1,2);var(a,b)=item;return a+b;");
        yield return Case("generic_body_keeps_replacement", "readonly record struct R<T>(T Value,int Tag)where T:unmanaged{public void Deconstruct(out T first,out int second){first=Value;second=Tag+4;}public int Read(){var(a,b)=this;return b+3;}}", "R<int> item=new(1,0);return item.Read();");
        yield return Case("interface", "interface I{void Deconstruct(out int left,out int right);}readonly record struct R(int X,int Y):I{" + Members + "}", "R item=new(1,2);return Read(item);", "static int Read<T>(T item)where T:unmanaged,I{var(a,b)=item;return a+b;}");
        yield return Case("interface_named_pattern", "interface I{void Deconstruct(out int left,out int right);}readonly record struct R(int X,int Y):I{" + Members + "}", "R item=new(1,2);return Read(item);", "static int Read<T>(T item)where T:unmanaged,I=>item is(left:3,right:4)?7:0;");
        yield return Case("readonly_input", body: "R item=new(1,2);return Read(in item);", helpers: "static int Read(in R item){var(a,b)=item;return a+b;}");
        yield return Case("receiver_once", body: "int calls=0;var(a,b)=Make(ref calls);return calls==1?a+b:0;", helpers: "static R Make(ref int calls){calls++;return new(1,2);}");
        yield return Case("original_unchanged", body: "R item=new(1,2);var(a,b)=item;return item.X==1&&item.Y==2?a+b:0;");
        yield return Case("single_position", "readonly record struct R(int Value){public void Deconstruct(out int value){value=Value+4;}}", "R item=new(3);item.Deconstruct(out var value);return value;");
        yield return Case("owned_text", "readonly record struct R(string Text,int Tag){public void Deconstruct(out string text,out int tag){text=$\"{Text}\";tag=Tag+4;}}", "R item=new($\"{3}\",0);var(a,b)=item;return a==\"3\"&&b==4?7:0;", allocations: 2);
        yield return Case("owned_leaf", "readonly record struct R(Leaf Child,int Tag){public void Deconstruct(out Leaf child,out int tag){child=new(){Value=Child.Value};tag=Tag;}}", "R item=new(new(){Value=3},4);var(child,tag)=item;return child.Value+tag;", allocations: 2);
        yield return Case("owned_discard", "readonly record struct R(Leaf First,Leaf Second){public void Deconstruct(out Leaf first,out Leaf second){first=new(){Value=First.Value+2};second=new(){Value=Second.Value+2};}}", "R item=new(new(){Value=1},new(){Value=2});var(_,second)=item;return second.Value+3;", allocations: 4);
        yield return Case("owned_foreach_return", "readonly record struct R(Leaf Child,int Tag){public void Deconstruct(out Leaf child,out int tag){child=new(){Value=Child.Value};tag=Tag;}}", "R[] items=[new(new(){Value=3},4),new(new(){Value=0},0)];foreach(var(child,tag)in items.IntoIter())return child.Value+tag;return 0;", allocations: 4);
        yield return Case("owned_query", "readonly record struct R(Leaf Child,int Tag){public void Deconstruct(out Leaf child,out int tag){child=new(){Value=Child.Value};tag=Tag;}}", "R item=new(new(){Value=3},4);bool found=item is({Value:3},4);return found&&item.Child.Value==3?7:0;", allocations: 2);
        yield return Case("owned_array", "readonly record struct R(int[] Values,int Tag){public void Deconstruct(out int[] values,out int tag){ReadOnlySpan<int> view=Values;values=view.ToArray();tag=Tag;}}", "R item=new(new[]{3},4);var(values,tag)=item;return values[0]+tag;", allocations: 2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Explicit_record_deconstruct_matches_csharp_and_resources(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, IterationCases.CSharpAdapter));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("private void Deconstruct(out int first,out int second){first=0;second=0;}")]
    [InlineData("internal void Deconstruct(out int first,out int second){first=0;second=0;}")]
    [InlineData("public static void Deconstruct(out int first,out int second){first=0;second=0;}")]
    [InlineData("public int Deconstruct(out int first,out int second){first=0;second=0;return 7;}")]
    [InlineData("public void Deconstruct(ref int first,out int second){second=0;}")]
    [InlineData("public void Deconstruct(in int first,out int second){second=0;}")]
    public void Invalid_positional_signatures_are_rejected(string method)
    {
        var source = Source("readonly record struct R(int X,int Y){" + method + "}", "return 0;");
        Assert.ThrowsAny<Exception>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3028");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("readonly record struct R(int X,int Y){public void Deconstruct(out int first,out int second){first=0;}}", "return 0;", "SHP2001")]
    [InlineData("readonly record struct R<T>(T Value,int Tag){public void Deconstruct(out T first,out int second){first=Value;second=Tag;}}", "return 0;", "OWN2006")]
    [InlineData(Point, "R item=new(1,2);int a;item.Deconstruct(out a,out a);return 0;", "OWN2002")]
    [InlineData(Point, "R item=new(1,2);return item is(X:3,Y:4)?7:0;", "SHP3052")]
    [InlineData("readonly record struct R(Leaf Child,int Tag){public void Deconstruct(out Leaf child,out int tag){child=new(){Value=Child.Value};tag=Tag;}}", "R[] items=[new(new(){Value=3},4)];foreach(var(child,tag)in items)return child.Value+tag;return 0;", "SHP3014")]
    public void Existing_initialization_ownership_and_names_are_preserved(string types, string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(types, body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "generic_body_keeps_replacement" or "owned_foreach_return")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_record_deconstruct_executes(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Fact]
    public void Replacement_has_no_duplicate_synthesized_target_and_keeps_attributes()
    {
        const string attributes = "[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]";
        var compilation = FrontendTests.Compile(Source("readonly record struct R(int X,int Y){" + attributes + Members + "public void Deconstruct(out int a,out int b,out int c){a=0;b=0;c=0;}}", "R item=new(1,2);var(a,b)=item;return a+b;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var members = compilation.Lir!.Functions.Where(f => f.Symbol.Container == "R" && f.Symbol.SourceName == "Deconstruct").ToArray();
        Assert.Equal(2, members.Length);
        var replacement = Assert.Single(members, f => f.Symbol.Parameters.Count == 3);
        Assert.True(replacement.Symbol.NoInlining);
        Assert.Equal("first", replacement.Symbol.Parameters[1].Name);
        Assert.Contains(compilation.Lir.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirCall>(), call => ReferenceEquals(call.Function, replacement.Symbol));
        compilation.EmitLlvm();
    }

    [Fact]
    public void Substitution_only_signature_collapse_keeps_the_synthesized_member()
    {
        var compilation = FrontendTests.Compile((string)Values().Single(row => (string)row[0] == "generic_signature_collapse")[1]);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var members = compilation.Lir!.Functions.Where(f => f.Symbol.SourceName == "Deconstruct").ToArray();
        Assert.Equal(2, members.Length);
        Assert.Contains(members, f => f.Symbol.Parameters[1].Name == "Value");
        var specific = Assert.Single(members, f => f.Symbol.Parameters[1].Name == "a");
        Assert.Contains(compilation.Lir.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirCall>(), call => ReferenceEquals(call.Function, specific.Symbol));
        compilation.EmitLlvm();
    }
}
