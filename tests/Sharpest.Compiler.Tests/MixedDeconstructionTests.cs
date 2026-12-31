using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MixedDeconstructionTests
{
    private static string Source(string body, string helpers = "") => """
        class Leaf{public int Value;}
        class Box{public Leaf Child;public int Tag;}
        readonly record struct Point(int X,int Y);
        class Factory{public void Deconstruct(out Leaf a,out Leaf b){a=new Leaf{Value=3};b=new Leaf{Value=4};}}
        static class Program{
            static Leaf Make(int value)=>new Leaf{Value=value};
            static Box MakeBox(int value)=>new Box{Child=Make(value),Tag=value};
            static int Take(Leaf value)=>value.Value;
            static Point Once(ref int calls){calls++;return new Point(3,4);}
            static int Mark(ref int calls,int value){calls=calls*10+value;return value-1;}
            static (int,int,int) Triple(ref int calls){calls=calls*10+3;return(2,3,2);}
            static T Choose<T>(T old,T value){(old,var moved)=(value,old);return moved;}
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["typed", "int old=0;(old,int added)=(3,4);return old+added;", 7, 0];
        yield return ["inferred", "int old=0;(old,var added)=(3,4);return old+added;", 7, 0];
        yield return ["reversed", "int old=0;(int added,old)=(3,4);return old+added;", 7, 0];
        yield return ["snapshot", "int old=3;(old,var added)=(4,old);return old+added;", 7, 0];
        yield return ["tuple_value", "var source=(X:3,Y:4);int old=0;(old,var added)=source;return old+added;", 7, 0];
        yield return ["nested", "int old=0;((old,int added),var tag)=((3,4),7);return tag==7?old+added:0;", 7, 0];
        yield return ["nested_var", "int old=0;(old,var(left,right))=(9,(3,4));return left+right;", 7, 0];
        yield return ["record", "int old=0;(old,int added)=new Point(3,4);return old+added;", 7, 0];
        yield return ["nested_record", "int old=0;((old,var added),int tag)=(new Point(3,4),7);return tag==7?old+added:0;", 7, 0];
        yield return ["source_once", "int calls=0,old=0;(old,var added)=Once(ref calls);return calls==1?old+added:0;", 7, 0];
        yield return ["target_order", "int calls=0;int[] items={0,0};(items[Mark(ref calls,1)],int added,items[Mark(ref calls,2)])=Triple(ref calls);return calls==123?items[0]+added+items[1]:0;", 7, 1];
        yield return ["existing_underscore", "int _=9;(var added,_)=(3,4);return added+_;", 7, 0];
        yield return ["declared_discard", "int _=9,old=0;(old,var _)=(3,4);return old+_-5;", 7, 0];
        yield return ["discard", "int old=0;(old,int added,_)=(3,4,9);return old+added;", 7, 0];
        yield return ["nullable", "int old=0;(old,int? missing)=(7,null);return old+(missing??0);", 7, 0];
        yield return ["constant_narrow", "int old=0;(byte added,old)=(3,4);return added+old;", 7, 0];
        yield return ["target_typed_new", "int old=0;(Leaf added,old)=(new(){Value=3},4);return added.Value+old;", 7, 1];
        yield return ["owned_source", "var source=(Make(3),4);int old=0;(var added,old)=source;return Take(added)+old;", 7, 1];
        yield return ["owned_replacement", "Leaf old=Make(8);(old,var added)=(Make(3),Make(4));return Take(old)+Take(added);", 7, 3];
        yield return ["owned_deconstruct", "Leaf old=Make(8);(old,var added)=new Factory();return Take(old)+Take(added);", 7, 4];
        yield return ["generic_copy", "return Choose(7,9);", 7, 0];
        yield return ["generic_owner", "Leaf result=Choose(Make(3),Make(4));return result.Value+4;", 7, 2];
        yield return ["loop", "int sum=0;for(int i=0;i<2;i++){int old=0;(old,int added)=(3,4);sum+=old+added;}return sum;", 14, 0];
        yield return ["branch", "int old=0;if(true){(old,var added)=(3,4);return old+added;}return 0;", 7, 0];
        yield return ["for_initializer", "int sum=0,old=0;for((old,int added)=(3,4);added<6;added++)sum+=old;return sum+old-2;", 7, 0];
        yield return ["for_typed_declaration", "int sum=0;for((int left,int right)=(3,4);left<5;left++)sum+=right;return sum-1;", 7, 0];
        yield return ["for_var_declaration", "int sum=0;for(var(left,right)=(3,4);left<5;left++)sum+=right;return sum-1;", 7, 0];
        yield return ["for_under_switch", "int sum=0,old=0;switch(0){case 0:for((old,int added)=(3,4);added<5;added++)sum+=old+added;break;}return sum;", 7, 0];
        yield return ["for_owned", "Leaf old=Make(8);int sum=0;for((old,var added)=(Make(3),Make(4));true;){sum=Take(old)+Take(added);break;}return sum;", 7, 3];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("int old=0;(old,int old)=(3,4);return 0;", "SHP1003")]
    [InlineData("int old=0;(old,int added,int added)=(3,4,5);return 0;", "SHP1003")]
    [InlineData("int old=0;int value=added;(old,int added)=(3,4);return 0;", "SHP1002")]
    [InlineData("int old=0;(old,int added)=(added,4);return 0;", "SHP1002")]
    [InlineData("int old;(old,int added)=(old,4);return 0;", "SHP2001")]
    [InlineData("int old=0;(old,int added)=(3,4);{int added=9;}return 0;", "SHP1003")]
    [InlineData("int old=0;(old,byte added)=(3,300);return 0;", "SHP1004")]
    [InlineData("int old=0;var source=(3,4);(old,byte added)=source;return 0;", "SHP1004")]
    [InlineData("int old=0;(old,int added)+=(3,4);return 0;", "SHP3052")]
    [InlineData("int old=0;var result=((old,int added)=(3,4));return 0;", "SHP3052")]
    [InlineData("int old=0;if(true)(old,int added)=(3,4);return 0;", "SHP1004")]
    [InlineData("int old=0;switch(0){case 0:(old,int added)=(3,4);break;}return 0;", "SHP3025")]
    [InlineData("int old=0;for((old,int added)=(3,4);added<5;added++){}return added;", "SHP1002")]
    [InlineData("Leaf old=Make(8);(old,var added)=(Make(3),Make(4));Take(added);return added.Value;", "OWN2001")]
    [InlineData("Leaf old=Make(8);int sum=0;for((old,var added)=(Make(3),Make(4));sum==0;){sum=Take(old)+Take(added);}return sum;", "OWN2001")]
    [InlineData("int[] items={0};(items,var added,items[0])=(new int[1],4,3);return 0;", "OWN2002")]
    [InlineData("Box[] items={MakeBox(0)};(items[0],int added,items[0].Child.Value)=(MakeBox(3),4,5);return 0;", "OWN2002")]
    public void Invalid_scopes_conversions_moves_and_saved_addresses_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static T Bad<T>(T old,T value){(old,var added)=(value,value);return added;}", "OWN2001")]
    [InlineData("static void Bad(in Leaf old,Leaf value){(old,var added)=(value,Make(4));}", "SHP3006")]
    [InlineData("static ref readonly int Bad(){int old=0;(old,int added)=(3,4);return ref added;}", "SHP3010")]
    public void Unused_templates_readonly_targets_and_borrow_escapes_are_checked(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Old_targets_and_discarded_outputs_are_dropped_before_the_next_statement()
    {
        var compilation = FrontendTests.Compile(Source("Leaf old=Make(8);(old,var kept,_)=(Make(3),Make(4),Make(5));Leaf next=Make(7);return kept.Value+next.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(11, result.ExitCode);
        Assert.Equal(5, result.AllocationCount);
        Assert.Equal(5, result.DropCount);
        Assert.Equal(new[]{"allocate:Leaf#1","allocate:Leaf#2","allocate:Leaf#3","allocate:Leaf#4","drop:Leaf#1","drop:Leaf#4","allocate:Leaf#5","drop:Leaf#5","drop:Leaf#3","drop:Leaf#2"}, result.Events);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "target_order" or "owned_deconstruct" or "generic_owner" or "nested_var" or "for_owned")
        .SelectMany(c => new[]{false,true}.Select(optimize => c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
