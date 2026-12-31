using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PositionalPatternTests
{
    private static string Source(string body, string extra = "", string helpers = "") => """
        using System;
        readonly record struct Point(int X,int Y);
        readonly record struct Box<T>(T Value,int Tag);
        interface IParts{void Deconstruct(out int x,out int y);}
        struct Mutable:IParts{
            public int X;public int Y;
            public void Deconstruct(out int x,out int y){x=X;y=Y;X++;}
        }
        struct Reader{
            public Leaf Child;
            public readonly void Deconstruct(out int x,out int y){x=Child.Value;y=4;}
        }
        struct Owner{
            public Leaf Child;
            public void Deconstruct(out int x,out int y){x=Child.Value;y=4;}
        }
        class Leaf{
            public int Value;
            public void Deconstruct(out int x,out int y){x=Value;y=4;}
        }
        class Factory:IParts{
            public int Calls;
            public void Deconstruct(out int x,out int y){Calls++;x=3;y=4;}
        }
        class Outputs{
            public int Calls;
            public void Deconstruct(out Leaf x,out Leaf y){Calls++;x=new(){Value=3};y=new(){Value=4};}
        }
        struct External<T> where T:unmanaged{public T Value;}
        class Holder{public Mutable Value;}
        static class Extensions{
            public static void Deconstruct<T>(this External<T> value,out T item,out int tag) where T:unmanaged{item=value.Value;tag=4;}
        }
        """ + extra + """
        static class Program{
            static (int,int) Next(ref int calls){calls++;return (3,4);}
            static Factory Once(ref int calls){calls++;return new();}
            static int CopyParts<T>(T value) where T:unmanaged,IParts=>value is (var x,var y)?x+y:0;
            static int ClassParts<T>(ref T value) where T:class,IParts=>value is (var x,var y)?x+y:0;
            static int Read(in Reader value)=>value is (var x,var y)?x+y:0;
            static int ReadMutable(in Mutable value)=>value is (var x,var y)?x+y:0;
            static ref Mutable Back(ref Mutable value)=>ref value;
            static int ReadRef(ref Mutable value)=>value is (var x,var y) && value.X==3?x+y:0;
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["tuple", "var value=(3,4);return value is (var x,int y)?x+y:0;", 0];
        yield return ["record", "Point value=new(3,4);return value is Point(>0 and var x,4) whole?x+whole.Y:0;", 0];
        yield return ["nested", "var value=(new Point(3,4),7);return value is ((var x,var y),7)?x+y:0;", 0];
        yield return ["long", "return (1,2,3,4,5,6,7,8,9) is (1,2,3,4,5,6,var x,8,9)?x:0;", 0];
        yield return ["scalar_leaf", "byte b=3;char c='A';bool ok=true;return (b,c,ok) is (>0 and var x,'A',true)?x+4:0;", 0];
        yield return ["string_leaf", "var value=(\"A\",7);return value is (\"B\" or \"A\",var x)?x:0;", 0];
        yield return ["named_tuple", "var value=(left:3,right:4);return value is (left:var x,right:var y)?x+y:0;", 0];
        yield return ["named_output", "External<int> value=new(){Value=3};return value is (item:var x,tag:var y)?x+y:0;", 0];
        yield return ["source_once", "int calls=0;return Next(ref calls) is (var x,var y) && calls==1?x+y:0;", 0];
        yield return ["class_once", "int calls=0;return Once(ref calls) is (var x,var y) && calls==1?x+y:0;", 1];
        yield return ["class_mutation", "Factory value=new();bool found=value is (3,4);return found && value.Calls==1?7:0;", 1];
        yield return ["mutable_receiver", "Mutable value=new(){X=3,Y=4};return value is (var x,var y) && value.X==4?x+y:0;", 0];
        yield return ["nested_copy_receiver", "var value=(new Mutable{X=3,Y=4},7);return value is ((var x,var y),7) && value.Item1.X==3?x+y:0;", 0];
        yield return ["readonly_copy_receiver", "Mutable value=new(){X=3,Y=4};return ReadMutable(in value)==7 && value.X==3?7:0;", 0];
        yield return ["field_receiver", "Holder value=new(){Value=new(){X=3,Y=4}};return value.Value is (var x,var y) && value.Value.X==3?x+y:0;", 1];
        yield return ["element_receiver", "Mutable[] values={new(){X=3,Y=4}};return values[0] is (var x,var y) && values[0].X==3?x+y:0;", 1];
        yield return ["ref_receiver", "Mutable value=new(){X=3,Y=4};return Back(ref value) is (var x,var y) && value.X==3?x+y:0;", 0];
        yield return ["ref_parameter", "Mutable value=new(){X=3,Y=4};return ReadRef(ref value)==7 && value.X==3?7:0;", 0];
        yield return ["ref_local", "Mutable value=new(){X=3,Y=4};ref Mutable alias=ref value;return alias is (var x,var y) && value.X==3?x+y:0;", 0];
        yield return ["nested_whole_capture", "var value=(new Mutable{X=3,Y=4},7);return value is ((var x,var y),7) whole && whole.Item1.X==3?x+y:0;", 0];
        yield return ["mutated_whole_capture", "Mutable value=new(){X=3,Y=4};return value is Mutable(var x,var y) whole && whole.X==4?x+y:0;", 0];
        yield return ["readonly_owner", "Reader value=new(){Child=new(){Value=3}};return Read(in value)==7?value.Child.Value+4:0;", 1];
        yield return ["owned_tuple", "var value=(new Leaf{Value=3},4);bool found=value is (_,4);return found?value.Item1.Value+value.Item2:0;", 1];
        yield return ["nested_owned", "var value=(new Leaf{Value=3},4);return value is ((var x,4),4)?x+value.Item2:0;", 1];
        yield return ["owned_outputs", "Outputs value=new();return value is ((3,4),(4,4)) && value.Calls==1?7:0;", 3];
        yield return ["failed_outputs", "Outputs value=new();return value is ((8,4),_) ?0:value.Calls+6;", 3];
        yield return ["nullable_present", "(int,int)? value=(3,4);return value is (var x,var y)?x+y:0;", 0];
        yield return ["nullable_absent", "(int,int)? value=null;return value is (var x,var y)?x+y:7;", 0];
        yield return ["nullable_leaf", "int? number=3;return (number,4) is (int x,var y)?x+y:0;", 0];
        yield return ["outer_not", "var value=(3,4);if(value is not (>0 and var x,var y))return 0;return x+y;", 0];
        yield return ["no_capture_or", "return (3,4) is (0,4) or (3,4)?7:0;", 0];
        yield return ["short_circuit", "int calls=0;if(false && Once(ref calls) is (var x,var y))return x+y;return calls+7;", 0];
        yield return ["right_and", "return (3,4) is (>0 and var x,var y) && x==3?x+y:0;", 0];
        yield return ["bool_comparison", "if(((3,4) is (var x,var y))==true)return x+y;return 0;", 0];
        yield return ["irrefutable", "bool found=(3,4) is (var x,var y);return x+y;", 0];
        yield return ["loop", "int total=0;for(int i=0;(i,4) is (<2 and var x,var y);i++){total+=x+y;}return total-2;", 0];
        yield return ["guard", "return 7 switch{7 when (3,4) is (var x,var y)=>x+y,_=>0};", 0];
        yield return ["generic_record", "return new Box<int>(3,4) is (var x,var y)?x+y:0;", 0];
        yield return ["generic_interface", "return CopyParts(new Mutable{X=3,Y=4});", 0];
        yield return ["generic_class", "Factory value=new();return ClassParts(ref value)==7 && value.Calls==1?7:0;", 1];
        yield return ["copy_capture", "return ((3,4),7) is (var pair,7)?pair.Item1+pair.Item2:0;", 0];
        yield return ["conditional_ref", "int other=0;ref int value=ref((3,4) is (>0 and var x,var y)?ref x:ref other);return value+4;", 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Queries_match_csharp_and_preserve_resources(string name, string body, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("return (3,4) is (var x,var y,var z)?0:7;", "SHP3052")]
    [InlineData("return (3,4) is (byte x,var y)?0:7;", "SHP3020")]
    [InlineData("return (3,4) is (bad:var x,var y)?0:7;", "SHP3052")]
    [InlineData("return new Point(3,4) is Point(var x,var y){Missing:3}?7:0;", "SHP3003")]
    [InlineData("return (3,4) is (var x,var x)?7:0;", "SHP1003")]
    [InlineData("int x=0;return (3,4) is (var x,var y)?7:0;", "SHP1003")]
    [InlineData("int old=x;return (3,4) is (var x,var y)?7:0;", "SHP1002")]
    [InlineData("return (3,4) is (var x,4) or (3,4)?7:0;", "SHP3020")]
    [InlineData("return (3,4) is (not var x,4)?7:0;", "SHP3020")]
    [InlineData("bool found=(3,4) is (>0 and var x,var y);return x;", "SHP2001")]
    [InlineData("if((3,4) is (var x,0)){}return x;", "SHP2001")]
    [InlineData("while((3,4) is (var x,var y)){break;}return x;", "SHP1002")]
    [InlineData("var value=(new Leaf(),4);return value is (var leaf,4)?leaf.Value:0;", "SHP3029")]
    [InlineData("Outputs value=new();return value is (var x,_)?x.Value:0;", "SHP3029")]
    [InlineData("Owner value=new(){Child=new()};return value is (_,4)?7:0;", "SHP3052")]
    [InlineData("Factory value=new();Factory moved=value;return value is (3,4)?7:0;", "OWN2001")]
    public void Invalid_shapes_scopes_captures_and_moves_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("static int Bad(in Factory value)=>value is (3,4)?7:0;", "SHP3006")]
    [InlineData("static int Bad<T>(T value) where T:IParts=>value is (var x,var y)?x+y:0;", "SHP3052")]
    [InlineData("static int Bad(in Owner value)=>value is (var x,var y)?x+y:0;", "SHP3052")]
    [InlineData("static ref int Bad(){bool found=(3,4) is (var x,var y);return ref x;}", "SHP3010")]
    [InlineData("static ref readonly Mutable RefInput(in Mutable value)=>ref value;static int Bad()=>RefInput(new Mutable{X=3,Y=4}) is (var x,var y)?x+y:0;", "SHP3010")]
    public void Unused_templates_and_readonly_receivers_are_checked(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helpers: helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Open_extension_selection_is_preserved_for_positional_queries()
    {
        var source = """
            namespace N{
                struct Concrete{public readonly void Deconstruct(out int x,out int y){x=8;y=9;}}
                static class Extensions{public static void Deconstruct<T>(this T value,out int x,out int y) where T:unmanaged{x=3;y=4;}}
                static class Program{
                    static int Read<T>(T value) where T:unmanaged=>value is (var x,var y)?x+y:0;
                    static int Main()=>Read(new Concrete());
                }
            }
            """;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Fact]
    public void Readonly_extension_can_query_an_owning_struct_without_consuming_it()
    {
        var source = Source("ExternalOwner value=new(){Child=new(){Value=3}};return value is (var x,var y) && value.Child.Value==3?x+y:0;",
            "struct ExternalOwner{public Leaf Child;} static class Borrowing{public static void Deconstruct(this in ExternalOwner value,out int x,out int y){x=value.Child.Value;y=4;}}");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        var consuming = FrontendTests.Compile(source.Replace("this in ExternalOwner", "this ExternalOwner"));
        Assert.False(consuming.Success);
        Assert.Contains(consuming.Diagnostics, diagnostic => diagnostic.Code == "SHP3052");
    }

    [Fact]
    public void Owned_outputs_are_dropped_on_both_condition_edges_before_the_body()
    {
        foreach (var pattern in new[]{"((3,4),_)","((8,4),_)"})
        {
            var compilation = FrontendTests.Compile(Source("Outputs value=new();if(value is "+pattern+"){Leaf next=new(){Value=7};return next.Value;}else{Leaf next=new(){Value=7};return next.Value;}"));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(4, result.AllocationCount);
            Assert.Equal(4, result.DropCount);
            Assert.Equal(new[]{"allocate:Leaf#2","allocate:Leaf#3","drop:Leaf#2","drop:Leaf#3","allocate:Leaf#4","drop:Leaf#4"}, result.Events.Where(item => item.Contains("Leaf#")));
        }
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "source_once" or "owned_outputs" or "failed_outputs" or "nullable_present" or "generic_class" or "element_receiver" or "nested_copy_receiver")
        .SelectMany(row => new[]{false,true}.Select(optimize => row.Append((object)optimize).ToArray()));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_queries_preserve_values(string name, string body, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
