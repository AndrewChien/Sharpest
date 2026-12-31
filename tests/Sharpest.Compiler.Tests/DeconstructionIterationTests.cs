using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class DeconstructionIterationTests
{
    private const string AttributeDefinition = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private static string Source(string body, string helpers = "") => """
        using System;
        using System.Collections.Generic;
        using Sharpest.Collections;
        interface IReadParts{[Sharpest.CompilerServices.ReadOnlyReceiver]void Deconstruct(out int x,out int y);}
        readonly record struct Point(int X,int Y):IReadParts;
        interface IGenericParts<T>{[Sharpest.CompilerServices.ReadOnlyReceiver]void Deconstruct(out T x,out int y);}
        readonly record struct GenericPoint<T>(T X,int Y):IGenericParts<T> where T:unmanaged;
        struct Mutable{
            public int X;public int Y;
            public void Deconstruct(out int x,out int y){x=X;y=Y;X++;}
        }
        class Leaf{public int Value;}
        class Reader:IReadParts{
            public int X;public int Y;
            [Sharpest.CompilerServices.ReadOnlyReceiver]
            public void Deconstruct(out int x,out int y){x=X;y=Y;}
        }
        class MutableReader{
            public int Calls;
            public void Deconstruct(out int x,out int y){Calls++;x=3;y=4;}
        }
        class Factory{
            [Sharpest.CompilerServices.ReadOnlyReceiver]
            public void Deconstruct(out Leaf x,out Leaf y){x=new Leaf{Value=3};y=new Leaf{Value=4};}
        }
        struct Owner{
            public Leaf Child;
            public void Deconstruct(out Leaf child,out int tag){child=Child;Child=new Leaf{Value=0};tag=4;}
        }
        readonly struct Nested{
            public void Deconstruct(out Point pair,out int code){pair=new Point(3,4);code=7;}
        }
        struct External<T> where T:unmanaged {public T Value;}
        static class Extensions{
            public static void Deconstruct<T>(this External<T> value,out T item,out int tag) where T:unmanaged {item=value.Value;tag=4;}
        }
        static class Program{
            static Point[] Numbers()=>new Point[]{new(3,4),new(5,6)};
            static Point[] Once(ref int calls){calls++;return Numbers();}
            static Reader[] Readers()=>new Reader[]{new(){X=3,Y=4}};
            static Factory[] Makers()=>new Factory[]{new()};
            static Owner[] Owned()=>new Owner[]{new(){Child=new Leaf{Value=3}},new(){Child=new Leaf{Value=5}}};
            static int Take(Leaf value)=>value.Value;
            static int Borrow<T>(T[] values) where T:unmanaged,IReadParts {int sum=0;foreach(var(a,b) in values)sum+=a+b;return sum;}
            static int ClassBorrow<T>(T[] values) where T:class,IReadParts {int sum=0;foreach(var(a,b) in values)sum+=a+b;return sum;}
            static int Consume<T>(T[] values) where T:IReadParts {int sum=0;foreach(var(a,b) in values.IntoIter())sum+=a+b;return sum;}
            static int Extension<T>(External<T>[] values) where T:unmanaged {int sum=0;foreach(var(item,tag) in values)sum+=tag+3;return sum;}
            static int GenericRecord<T,U>(T[] values) where T:unmanaged,IGenericParts<U> where U:unmanaged {int sum=0;foreach(var(a,b) in values)sum+=b;return sum;}
            static Leaf First(){foreach(var(child,tag) in Owned().IntoIter())return child;return new Leaf{Value=0};}
            static Leaf FirstGenerated(){foreach(var(child,_) in Makers())return child;return new Leaf{Value=0};}
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["record", "int sum=0;foreach(var(a,b) in Numbers())sum+=a+b;return sum;", 18, 1];
        yield return ["typed", "int sum=0;foreach((int a,int b) in Numbers())sum+=a+b;return sum;", 18, 1];
        yield return ["mixed", "int sum=0;foreach((var a,int b) in Numbers())sum+=a+b;return sum;", 18, 1];
        yield return ["nested_user", "int sum=0;foreach(var((a,b),tag) in new Nested[]{new()})sum+=a+b;return sum;", 7, 0];
        yield return ["nested_tuple", "var items=new (Point,int)[]{(new Point(3,4),7)};int sum=0;foreach(var((a,b),tag) in items)sum+=a+b;return sum;", 7, 1];
        yield return ["mutable_snapshot", "Mutable[] items={new(){X=3,Y=4}};int sum=0;foreach(var(a,b) in items)sum+=a+b;return items[0].X==3?sum:0;", 7, 1];
        yield return ["source_once", "int calls=0;int sum=0;foreach(var(a,b) in Once(ref calls))sum+=a+b;return calls==1?sum:0;", 18, 1];
        yield return ["list", "List<Point> items=new(4){new(3,4)};int sum=0;foreach(var(a,b) in items)sum+=a+b;return sum;", 7, 1];
        yield return ["span", "var items=Numbers();ReadOnlySpan<Point> view=items;int sum=0;foreach(var(a,b) in view.Slice(1))sum+=a+b;return sum;", 11, 1];
        yield return ["empty", "int sum=0;foreach(var(a,b) in new Point[0])sum++;return sum;", 0, 0];
        yield return ["break", "int sum=0;foreach(var(a,b) in Numbers()){sum+=a+b;break;}return sum;", 7, 1];
        yield return ["continue", "int sum=0;foreach(var(a,b) in Numbers()){if(a==3)continue;sum+=a+b;}return sum;", 11, 1];
        yield return ["readonly_class", "var items=Readers();int sum=0;foreach(var(a,b) in items)sum+=a+b;return sum+items[0].X-3;", 7, 2];
        yield return ["fresh_outputs", "int sum=0;foreach(var(a,b) in Makers()){a.Value++;sum+=Take(a)+Take(b);}return sum;", 8, 4];
        yield return ["fresh_return", "Leaf value=FirstGenerated();return value.Value;", 3, 4];
        yield return ["fresh_discard", "int sum=0;foreach(var(_,b) in Makers())sum+=Take(b);return sum;", 4, 4];
        yield return ["hybrid", "var items=new (Leaf,Factory)[]{(new Leaf{Value=3},new Factory())};int sum=0;foreach(var(original,(fresh,_)) in items){fresh.Value++;sum+=original.Value+Take(fresh);}return items[0].Item1.Value==3?sum:0;", 7, 5];
        yield return ["hybrid_reversed", "var items=new (Factory,Leaf)[]{(new Factory(),new Leaf{Value=3})};int sum=0;foreach(var((fresh,_),original) in items)sum+=Take(fresh)+original.Value;return sum;", 6, 5];
        yield return ["owned_consume", "int sum=0;foreach(var(child,tag) in Owned().IntoIter())sum+=Take(child)+tag;return sum;", 16, 5];
        yield return ["owned_break", "int sum=0;foreach(var(child,tag) in Owned().IntoIter()){sum+=Take(child)+tag;break;}return sum;", 7, 4];
        yield return ["owned_continue", "int sum=0;foreach(var(child,tag) in Owned().IntoIter()){if(child.Value==3)continue;sum+=Take(child)+tag;}return sum;", 9, 5];
        yield return ["owned_return", "Leaf value=First();return value.Value;", 3, 4];
        yield return ["generic_borrow", "return Borrow(new Point[]{new(3,4)});", 7, 1];
        yield return ["generic_class", "return ClassBorrow(Readers());", 7, 2];
        yield return ["generic_consume", "return Consume(Readers());", 7, 2];
        yield return ["generic_extension", "return Extension(new External<int>[]{new(){Value=3}});", 7, 1];
        yield return ["generic_record", "return GenericRecord<GenericPoint<int>,int>(new GenericPoint<int>[]{new(3,7)});", 7, 1];
        yield return ["mutable_class_consume", "int sum=0;foreach(var(a,b) in new MutableReader[]{new()}.IntoIter())sum+=a+b;return sum;", 7, 2];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, int expected, int allocations)
    {
        _ = name;
        var source = Source(body);
        Assert.Equal(expected, CSharpDifferentialTests.ExecuteCSharp(source, IterationCases.CSharpAdapter + AttributeDefinition, LanguageVersion.CSharp13));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("foreach(var(a,b,c) in Numbers()){}return 0;", "SHP3052")]
    [InlineData("foreach(var(a,b) in Numbers())a++;return 0;", "SHP3006")]
    [InlineData("foreach(var(a,b) in Makers())a=new Leaf{Value=0};return 0;", "SHP3006")]
    [InlineData("foreach(var(a,b) in Makers()){Take(a);Take(a);}return 0;", "OWN2001")]
    [InlineData("foreach(var(a,b) in Owned()){}return 0;", "SHP3014")]
    [InlineData("foreach(var(a,b) in new MutableReader[]{new()}){}return 0;", "SHP3006")]
    [InlineData("var items=new (Leaf,Factory)[]{(new Leaf{Value=3},new Factory())};foreach(var(original,(fresh,_)) in items)original.Value++;return 0;", "SHP3006")]
    [InlineData("var items=new (Leaf,Factory)[]{(new Leaf{Value=3},new Factory())};foreach(var(original,(fresh,_)) in items)Take(original);return 0;", "SHP3014")]
    [InlineData("List<Point> items=new(2){new(3,4)};foreach(var(a,b) in items)items.Add(new(5,6));return 0;", "OWN2002")]
    [InlineData("foreach(var(a,a) in Numbers()){}return 0;", "SHP1003")]
    [InlineData("foreach(var(a,b) in Numbers()){}return a;", "SHP1002")]
    public void Invalid_patterns_permissions_and_moves_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static int Bad<T>(T[] values) where T:IReadParts{foreach(var(a,b) in values){}return 0;}", "SHP3014")]
    [InlineData("static int Bad<T>(T[] values){foreach(var(a,b) in values){}return 0;}", "SHP3052")]
    public void Unused_open_templates_are_checked(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Fact]
    public void Fresh_discarded_outputs_are_dropped_before_the_body_allocates()
    {
        var compilation = FrontendTests.Compile(Source("foreach(var(_,kept) in Makers()){Leaf scratch=new(){Value=7};}return 0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(5, result.AllocationCount);
        Assert.Equal(5, result.DropCount);
        Assert.Equal(new[]{"allocate:Leaf","allocate:Leaf","drop:Leaf","allocate:Leaf","drop:Leaf","drop:Leaf"},
            result.Events.Where(e => e.Contains("Leaf#")).Select(e => e.Split('#')[0]));
    }

    [Fact]
    public void Open_extension_selection_remains_fixed_in_foreach()
    {
        var source = """
            struct Concrete{public readonly void Deconstruct(out int a,out int b){a=8;b=9;}}
            static class Extensions{public static void Deconstruct<T>(this T value,out int a,out int b) where T:unmanaged{a=3;b=4;}}
            static class Program{
                static int Read<T>(T[] values) where T:unmanaged{int sum=0;foreach(var(a,b) in values)sum+=a+b;return sum;}
                static int Main()=>Read(new Concrete[]{new()});
            }
            """;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Theory]
    [InlineData("interface I{void Deconstruct(out int a,out int b,out int c);}readonly record struct Point(int X,int Y):I;")]
    [InlineData("class Leaf{public int Value;}interface I{void Deconstruct(out Leaf a,out int b);}readonly record struct Point(Leaf X,int Y):I;")]
    public void Record_interfaces_still_require_an_available_matching_method(string types)
    {
        var compilation = FrontendTests.Compile(types + "static class Program{static int Main()=>0;}");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3041");
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "mutable_snapshot" or "hybrid" or "owned_return" or "generic_consume" or "generic_record")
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
