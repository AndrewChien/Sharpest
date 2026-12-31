using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DeconstructionTests
{
    private static string Source(string body, string extra = "", string helpers = "") => """
        using System;
        class Leaf{public int Value;}
        readonly record struct Point(int X,int Y);
        readonly record struct Box<T>(T Value,int Tag);
        readonly record struct Message(string Text,int Code);
        interface IParts{void Deconstruct(out int x,out int y);}
        struct Mutable:IParts{
            public int X;public int Y;
            public void Deconstruct(out int x,out int y){x=X;y=Y;X++;}
        }
        struct Owner{
            public Leaf Child;
            public void Deconstruct(out Leaf value,out int tag){value=Child;Child=new Leaf{Value=0};tag=4;}
        }
        struct OwnedParts:IParts{
            public Leaf Child;
            public void Deconstruct(out int x,out int y){x=Child.Value;y=4;}
        }
        class Projector:IParts{
            public int Calls;
            public int Mark(int value){Calls=Calls*10+value;return value-1;}
            public void Deconstruct(out int x,out int y){Calls=Calls*10+3;x=3;y=4;}
        }
        class Factory{
            public int Calls;
            public void Deconstruct(out Leaf x,out Leaf y){Calls++;x=new Leaf{Value=3};y=new Leaf{Value=4};}
        }
        readonly struct Nested{
            public void Deconstruct(out Point point,out int tag){point=new Point(3,4);tag=7;}
        }
        struct External<T> where T:unmanaged {public T Value;}
        struct RefParts{public int Value;}
        static class Extensions{
            public static void Deconstruct<T>(this External<T> value,out T item,out int tag) where T:unmanaged {item=value.Value;tag=4;}
        }
        static class RefExtensions{
            public static void Deconstruct(this ref RefParts value,out int item,out int tag){item=value.Value;tag=4;value.Value++;}
        }
        """ + extra + """
        static class Program{
            static Projector Once(ref int calls){calls++;return new Projector();}
            static T First<T>(Box<T> value) where T:unmanaged {var(item,tag)=value;return item;}
            static int ReadMutable(in Mutable value){var(x,y)=value;return x+y;}
            static int Parts<T>(T value) where T:IParts{var(x,y)=value;return x+y;}
            static int CopyParts<T>(in T value) where T:unmanaged,IParts{var(x,y)=value;return x+y;}
            static int ClassParts<T>(ref T value) where T:class,IParts{var(x,y)=value;return x+y;}
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["record", "Point value=new(3,4);var(x,y)=value;return x+y;", 0];
        yield return ["typed", "(int x,int y)=new Point(3,4);return x+y;", 0];
        yield return ["mixed", "(var x,int y)=new Point(3,4);return x+y;", 0];
        yield return ["discard", "var(_,y)=new Point(3,7);return y;", 0];
        yield return ["source_once", "int calls=0;var(x,y)=Once(ref calls);return calls==1?x+y:0;", 1];
        yield return ["mutable_source", "Mutable value=new(){X=3,Y=4};var(x,y)=value;return value.X==3?x+y:0;", 0];
        yield return ["readonly_copy", "Mutable value=new(){X=3,Y=4};return value.X==3?ReadMutable(in value):0;", 0];
        yield return ["mutable_temporary", "var(x,y)=new Mutable{X=3,Y=4};return x+y;", 0];
        yield return ["class_source", "Projector value=new();var(x,y)=value;return value.Calls==3?x+y:0;", 1];
        yield return ["class_temporary", "var(x,y)=new Projector();return x+y;", 1];
        yield return ["nested_user", "var((x,y),tag)=new Nested();return tag==7?x+y:0;", 0];
        yield return ["nested_tuple", "var((x,y),tag)=(new Point(3,4),7);return tag==7?x+y:0;", 0];
        yield return ["nested_typed", "((int x,int y),var tag)=new Nested();return tag==7?x+y:0;", 0];
        yield return ["assignment", "Point value=new(3,4);int x=0,y=0;(x,y)=value;return x+y;", 0];
        yield return ["assignment_result", "int x=0,y=0;var result=((x,y)=new Point(3,4));x=9;return result.x+result.y;", 0];
        yield return ["assignment_repeated", "int x=0;(x,x)=new Point(3,4);return x==4?7:0;", 0];
        yield return ["assignment_nested", "int x=0,y=0,tag=0;((x,y),tag)=new Nested();return tag==7?x+y:0;", 0];
        yield return ["assignment_order", "Projector value=new();int[] items={0,0};(items[value.Mark(1)],items[value.Mark(2)])=value;return value.Calls==123?items[0]+items[1]:0;", 2];
        yield return ["generic_record", "return First(new Box<int>(7,4));", 0];
        yield return ["generic_extension", "External<int> value=new(){Value=3};var(x,y)=value;return value.Value==3?x+y:0;", 0];
        yield return ["interface_struct", "return Parts(new Mutable{X=3,Y=4});", 0];
        yield return ["interface_owned_struct", "return Parts(new OwnedParts{Child=new Leaf{Value=3}});", 1];
        yield return ["interface_class", "return Parts(new Projector());", 1];
        yield return ["interface_unmanaged", "Mutable value=new(){X=3,Y=4};int result=CopyParts(in value);return value.X==3?result:0;", 0];
        yield return ["interface_class_borrow", "Projector value=new();int result=ClassParts(ref value);return value.Calls==3?result:0;", 1];
        yield return ["owned_outputs", "Factory value=new();var(x,y)=value;return value.Calls==1?x.Value+y.Value:0;", 3];
        yield return ["owned_struct", "Owner value=new(){Child=new Leaf{Value=3}};var(child,tag)=value;return child.Value+tag;", 2];
        yield return ["owned_discard", "Factory value=new();var(_,y)=value;return y.Value+3;", 3];
        yield return ["owned_assignment", "Factory value=new();Leaf x=new(){Value=8};int y=0;(x,_)=value;return x.Value+4;", 4];
        yield return ["loop", "int total=0;for(int i=0;i<3;i++){var(x,y)=new Point(3,4);total+=x+y;}return total==21?7:0;", 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name,string body,int allocations)
    {
        _ = name;
        var source=Source(body);
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(7,result.ExitCode);
        Assert.Equal(allocations,result.AllocationCount);
        Assert.Equal(allocations,result.DropCount);
    }

    [Theory]
    [InlineData("var(a,b,c)=new Point(3,4);return 0;","","SHP3052")]
    [InlineData("var(a,b)=new Message(\"3\",4);return 0;","","SHP3052")]
    [InlineData("var(a,b)=new Bad();return 0;","class Bad{public bool Deconstruct(out int a,out int b){a=3;b=4;return true;}}","SHP3052")]
    [InlineData("var(a,b)=new Bad();return 0;","class Bad{public void Deconstruct(ref int a,out int b){b=4;}}","SHP3052")]
    [InlineData("var(a,b)=new Bad();return 0;","class Bad{public static void Deconstruct(out int a,out int b){a=3;b=4;}}","SHP3052")]
    [InlineData("var(a,b)=new Bad();return 0;","class Bad{private void Deconstruct(out int a,out int b){a=3;b=4;}}","SHP1006")]
    [InlineData("var(a,b)=new Bad();return 0;","class Bad{public void Deconstruct<T>(out T a,out int b){a=default;b=4;}}","SHP3038")]
    [InlineData("Mutable value;var(a,b)=value;return 0;","","SHP2001")]
    [InlineData("Factory value=new();var(a,b)=value;Leaf moved=a;return a.Value;","","OWN2001")]
    [InlineData("Owner value=new(){Child=new Leaf{Value=3}};var(a,b)=value;return value.Child.Value;","","OWN2001")]
    [InlineData("int a=0;(a,var b,var c)=new Point(3,4);return 0;","","SHP3052")]
    [InlineData("RefParts value=new(){Value=3};var(a,b)=value;return 0;","","SHP3052")]
    public void Invalid_patterns_signatures_and_moves_are_rejected(string body,string extra,string code)
    {
        var compilation=FrontendTests.Compile(Source(body,extra));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
        Assert.Throws<InvalidOperationException>(()=>compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static int Bad(in Owner value){var(a,b)=value;return b;}","OWN2006")]
    [InlineData("static int Bad<T>(T value){var(a,b)=value;return 0;}","SHP3052")]
    [InlineData("static Leaf Bad(in Factory value){var(a,b)=value;return a;}","SHP3006")]
    [InlineData("static T Bad<T>(T value) where T:IParts{var(a,b)=value;return value;}","OWN2001")]
    [InlineData("static T Bad<T>(T value) where T:struct,IParts{var(a,b)=value;return value;}","OWN2001")]
    [InlineData("static int Bad<T>(in T value) where T:IParts{var(a,b)=value;return a+b;}","OWN2006")]
    public void Unused_templates_and_readonly_receivers_are_checked(string helper,string code)
    {
        var compilation=FrontendTests.Compile(Source("return 0;",helpers:helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Fact]
    public void Discarded_owned_outputs_are_dropped_before_the_next_statement()
    {
        var compilation=FrontendTests.Compile(Source("Factory value=new();var(_,kept)=value;Leaf next=new(){Value=7};return kept.Value+next.Value;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();
        Assert.Equal(11,result.ExitCode);
        Assert.Equal(new[]{"allocate:Leaf#2","allocate:Leaf#3","drop:Leaf#2","allocate:Leaf#4","drop:Leaf#4","drop:Leaf#3"},result.Events.Where(e=>e.Contains("Leaf#")));
    }

    [Fact]
    public void Open_extension_binding_does_not_switch_to_a_concrete_instance_member()
    {
        var source="""
            namespace N{
                struct Concrete{public readonly void Deconstruct(out int a,out int b){a=8;b=9;}}
                static class Extensions{public static void Deconstruct<T>(this T value,out int a,out int b) where T:unmanaged {a=3;b=4;}}
                static class Program{
                    static int Read<T>(T value) where T:unmanaged {var(a,b)=value;return a+b;}
                    static int Main()=>Read(new Concrete());
                }
            }
            """;
        Assert.Equal(7,CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    public static IEnumerable<object[]> Native()=>Values()
        .Where(c=>(string)c[0] is "mutable_source" or "assignment_order" or "generic_extension" or "owned_assignment" or "interface_class" or "interface_owned_struct")
        .SelectMany(c=>new[]{false,true}.Select(optimize=>c.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_values_match_reference(string name,string body,int allocations,bool optimize)
    {
        _=allocations;
        var compilation=FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,name+".exe"),optimize);
        Assert.Equal(7,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }
}
