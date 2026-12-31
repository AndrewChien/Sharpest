using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class TupleEqualityTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        using System.Collections.Generic;
        enum Flag:byte{None,One}
        class Leaf{public int Value;}
        class Shell{public (int,int) Value;}
        struct Pair{public int Value;}
        readonly record struct Point(int X,int Y);
        readonly record struct Message(string Text,int Code);
        static class Program{
            static int Mark(ref int calls,int value){calls=calls*10+value;return value;}
            static bool Init(out int value){value=7;return true;}
            static string Text(int value)=>$"{value}";
            static (int Left,int Right) Numbers()=>(3,4);
            static (int,int) Eat(Shell value)=>value.Value;
            static (string Text,int Code) Owned()=>(Text(3),4);
            static int Read(in (string Text,int Code) value)=>value.Text=="3"?value.Code:0;
            static (string Text,int Code) Change(ref (string Text,int Code) value){value=Owned();return Owned();}
        """ + extra + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["literal", "return (3,4)==(3,4)?7:0;", 0];
        yield return ["self", "var a=Numbers();return a==a?7:0;", 0];
        yield return ["unequal", "return (3,4)!=(3,5)?7:0;", 0];
        yield return ["equal_not_unequal", "return (3,4)!=(3,4)?0:7;", 0];
        yield return ["names", "var a=(X:3,Y:4);var b=(A:3,B:4);return a==b?7:0;", 0];
        yield return ["nested", "return ((3,4),true)==((3,4),true)?7:0;", 0];
        yield return ["long", "return (1,2,3,4,5,6,7,8,9)!=(1,2,3,4,5,6,7,8,0)?7:0;", 0];
        yield return ["promote", "var a=((byte)3,(char)4);return a==(3,4)?7:0;", 0];
        yield return ["enum", "return (Flag.None,Flag.One)==(0,Flag.One)?7:0;", 0];
        yield return ["bool", "return (true,false)==(true,false)?7:0;", 0];
        yield return ["order", "int calls=0;bool same=(Mark(ref calls,1),Mark(ref calls,2))==(Mark(ref calls,3),Mark(ref calls,4));return !same&&calls==1234?7:0;", 0];
        yield return ["unequal_order", "int calls=0;bool different=(Mark(ref calls,1),Mark(ref calls,2))!=(Mark(ref calls,3),Mark(ref calls,4));return different&&calls==1234?7:0;", 0];
        yield return ["nested_order", "int calls=0;bool same=((Mark(ref calls,1),Mark(ref calls,2)),0)==((Mark(ref calls,3),Mark(ref calls,4)),0);return !same&&calls==1234?7:0;", 0];
        yield return ["value_once", "int calls=0;bool same=(Mark(ref calls,1),Numbers())==(1,Numbers());return same&&calls==1?7:0;", 0];
        yield return ["snapshot", "var a=Numbers();bool same=a==(a=(7,4));return !same&&a.Left==7?7:0;", 0];
        yield return ["copy_before_owner_move", "Shell value=new(){Value=(3,4)};return value.Value==Eat(value)?7:0;", 1];
        yield return ["leaf_snapshot", "int n=3;bool same=(n,n)==(n=7,n);return !same&&n==7?7:0;", 0];
        yield return ["out", "bool same=(false,0)==(Init(out int n),n);return !same&&n==7?7:0;", 0];
        yield return ["nullable_elements", "int? a=null;return (a,4)==(null,4)?7:0;", 0];
        yield return ["nullable_promotion", "byte? a=3;return (a,4)==((int?)3,4)?7:0;", 0];
        yield return ["nullable_both_empty", "(int,int)? a=null,b=null;return a==b&&!(a!=b)?7:0;", 0];
        yield return ["nullable_one_empty", "(int,int)? a=null,b=(3,4);return a!=b&&!(a==b)?7:0;", 0];
        yield return ["nullable_present", "(byte X,char Y)? a=((byte)3,(char)4);(int A,int B)? b=(3,4);return a==b?7:0;", 0];
        yield return ["nullable_literal", "(int,int)? a=(3,4);return a==(3,4)&&(3,4)==a?7:0;", 0];
        yield return ["nullable_rhs_evaluated", "(int,int)? a=null;int calls=0;bool same=a==(Mark(ref calls,1),Mark(ref calls,2));return !same&&calls==12?7:0;", 0];
        yield return ["nullable_nested", "(int,int)? a=null,b=null;return (a,7)==(b,7)?7:0;", 0];
        yield return ["default_element", "return (default,4)==(0,4)?7:0;", 0];
        yield return ["default_tuple", "(int,int) a=default;return a==default?7:0;", 0];
        yield return ["array_element", "var items=new (int,int)[]{(3,4)};return items[0]==(3,4)?7:0;", 1];
        yield return ["record", "return (new Point(3,4),7)==(new Point(3,4),7)?7:0;", 0];
        yield return ["string_literal", "return (\"abc\",7)==(\"abc\",7)?7:0;", 0];
        yield return ["string_borrow", "string text=Text(3);bool same=(text,4)==(\"3\",4);return same&&text==\"3\"?7:0;", 1];
        yield return ["owned_borrow", "var a=Owned();var b=Owned();bool same=a==b;return same&&Read(in a)==4&&Read(in b)==4?7:0;", 2];
        yield return ["owned_temporary", "return Owned()==Owned()?7:0;", 2];
        yield return ["owned_literal_temporary", "return (Text(3),4)==(Text(3),4)?7:0;", 2];
        yield return ["owned_record", "var a=new Message(Text(3),4);return (a,7)==(new Message(Text(3),4),7)&&a.Code==4?7:0;", 2];
        yield return ["nullable_owned", "(string Text,int Code)? a=Owned(),b=Owned();bool same=a==b;return same&&a.HasValue&&b.HasValue&&(a?.Code??0)==4?7:0;", 2];
        yield return ["nullable_owned_empty", "(string Text,int Code)? a=null,b=null;return a==b&&!(a!=b)?7:0;", 0];
        yield return ["nullable_owned_rhs", "(string Text,int Code)? a=null;return a!=(Text(3),4)?7:0;", 1];
        yield return ["in_parameter", "var a=Owned();return Same(in a)&&Read(in a)==4?7:0;", 1];
        yield return ["loop", "int sum=0;for(int i=0;i<3;i++){var a=Owned();if(a==(\"3\",4))sum++;}return sum==3?7:0;", 3];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, int allocations)
    {
        _ = name;
        var source = Source(body, "static bool Same(in (string Text,int Code) a)=>a==(\"3\",4);");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("return (3,4)==(3,4,5)?7:0;", "SHP3052")]
    [InlineData("return ((3,4),5)==(3,4)?7:0;", "SHP3052")]
    [InlineData("return (3,4)==7?7:0;", "SHP3052")]
    [InlineData("return (true,4)==(3,4)?7:0;", "SHP1004")]
    [InlineData("return (new Pair(),4)==(new Pair(),4)?7:0;", "SHP1004")]
    [InlineData("return (new Leaf(),4)==(new Leaf(),4)?7:0;", "SHP1004")]
    [InlineData("return (Flag.One,4)==(1,4)?7:0;", "SHP1004")]
    [InlineData("var a=Owned();return a==Change(ref a)?7:0;", "OWN2002")]
    [InlineData("var a=Owned();var moved=a;return a==moved?7:0;", "OWN2001")]
    [InlineData("(int,int) a;return a==(3,4)?7:0;", "SHP2001")]
    [InlineData("int n;return (0,n)==(1,2)?0:7;", "SHP2001")]
    [InlineData("return (X:3,X:4)==(3,4)?7:0;", "SHP3052")]
    public void Invalid_types_moves_and_conflicts_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static bool Bad<T>((T,int) a,(T,int) b)=>a==b;", "SHP1004")]
    [InlineData("static bool Bad<T>((T,int) a,(T,int) b) where T:unmanaged=>a==b;", "SHP1004")]
    [InlineData("static bool Bad(ref (string Text,int Code) a){var moved=a;return a==moved;}", "OWN2001")]
    public void Unused_templates_and_parameter_contracts_are_checked(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 7;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void All_temporary_resources_are_created_even_when_the_first_elements_differ()
    {
        var compilation = FrontendTests.Compile(Source("bool same=(0,Text(3))==(1,Text(4));return same?0:7;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.Equal(2, result.PeakLiveObjects);
        Assert.Equal(new[] { "allocate:string#1", "allocate:string#2", "drop:string#2", "drop:string#1" }, result.Events);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "order" or "owned_borrow" or "nullable_owned" or "nullable_rhs_evaluated" or "owned_literal_temporary" or "nullable_owned_rhs")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name, string body, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
