using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class TupleTests
{
    private static string Source(string body, string extra = "") => """
        using System;
        using System.Collections.Generic;
        class Leaf{public int Value;}
        struct Pair{public int Value;}
        class Cell{public (int Left,int Right) Item{get;set;}}
        static class Extensions{public static T Extract<T>(this (T Value,int Tag) value)=>value.Value;}
        static class Program{
            static (int Left,int Right) Make()=> (3,4);
            static (Leaf Child,int Tag) Own()=> (new Leaf{Value=3},4);
            static (T Value,int Tag) Wrap<T>(T value,int tag)=>(value,tag);
            static T First<T>((T Value,int Tag) value)=>value.Value;
            static T Echo<T>(T value)=>value;
            static int Next(ref int calls,int value){calls=calls*10+value;return value;}
            static int Read(in (int Left,int Right) value)=>value.Left+value.Right;
            static void Set(out (int Left,int Right) value){value=(3,4);}
            static void Sink(){}
        """ + extra + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["literal", "var x=(3,4);return x.Item1+x.Item2;", 7, 0];
        yield return ["names", "var x=(Left:3,Right:4);return x.Left+x.Right;", 7, 0];
        yield return ["typed", "(int Left,int Right) x=(3,4);return x.Left+x.Item2;", 7, 0];
        yield return ["inferred_names", "int left=3;int right=4;var x=(left,right);return x.left+x.right;", 7, 0];
        yield return ["member_name", "Pair item=new(){Value=3};var x=(item.Value,4);return x.Value+x.Item2;", 7, 0];
        yield return ["duplicate_inference", "int a=3;var x=(a,a);return x.Item1+x.Item2+1;", 7, 0];
        yield return ["explicit_wins", "int a=4;var x=(a:3,a);return x.a+x.Item2;", 7, 0];
        yield return ["positional_name", "var x=(Item1:3,Item2:4);return x.Item1+x.Item2;", 7, 0];
        yield return ["rename", "var a=(X:3,Y:4);(int Left,int Right) b=a;return b.Left+b.Right;", 7, 0];
        yield return ["drop_names", "var a=(X:3,Y:4);(int,int) b=a;return b.Item1+b.Item2;", 7, 0];
        yield return ["rename_mutation", "var a=(X:3,Y:4);(int Left,int Right) b=a;b.Left=9;return a.X+b.Right;", 7, 0];
        yield return ["promote", "var a=((byte)3,(char)4);(int Left,int Right) b=a;return b.Left+b.Right;", 7, 0];
        yield return ["target_constants", "(byte Left,byte Right) x=(3,4);return x.Left+x.Right;", 7, 0];
        yield return ["nested", "var x=(Point:(X:3,Y:4),Tag:7);return x.Point.X+x.Point.Y;", 7, 0];
        yield return ["nested_convert", "var x=((X:(byte)3,Y:(byte)4),true);((int A,int B) Point,bool Flag) y=x;return y.Flag?y.Point.A+y.Point.B:0;", 7, 0];
        yield return ["many", "var x=(0,1,2,3,4,5,6,7,8);return x.Item8;", 7, 0];
        yield return ["copy", "var x=(3,4);var y=x;y.Item1=9;return x.Item1+x.Item2;", 7, 0];
        yield return ["default", "(int Left,bool Flag) x=default;x.Left=7;return x.Left;", 7, 0];
        yield return ["return", "var x=Make();return x.Left+x.Right;", 7, 0];
        yield return ["temporary", "return Make().Left+Make().Right;", 7, 0];
        yield return ["in_parameter", "(int Left,int Right) x=(3,4);return Read(in x);", 7, 0];
        yield return ["out_parameter", "Set(out var x);return x.Left+x.Right;", 7, 0];
        yield return ["field_ref", "var x=(3,4);ref int first=ref x.Item1;first=7;return x.Item1;", 7, 0];
        yield return ["field_update", "var x=(3,4);x.Item1+=4;return x.Item1;", 7, 0];
        yield return ["property", "Cell x=new(){Item=(3,4)};return x.Item.Left+x.Item.Right;", 7, 1];
        yield return ["property_set", "Cell x=new();x.Item=(3,4);return x.Item.Left+x.Item.Right;", 7, 1];
        yield return ["array", "(int A,int B)[] x={(3,4),(1,2)};x[1].A=7;return x[0].A+x[0].B;", 7, 1];
        yield return ["list", "List<(int A,int B)> x=new(1){(3,4)};return x[0].A+x[0].B;", 7, 1];
        yield return ["nullable", "(int A,int B)? x=(3,4);return (x?.A??0)+(x?.B??0);", 7, 0];
        yield return ["nullable_context", "(int? A,int B) x=(null,7);return (x.A??0)+x.B;", 7, 0];
        yield return ["nullable_rename", "var x=(X:3,Y:4);(int A,int B)? y=x;return y.Value.A+y.Value.B;", 7, 0];
        yield return ["tuple_cast", "var x=(3,4);var y=((int A,int B))x;return y.A+y.B;", 7, 0];
        yield return ["generic_wrap", "var x=Wrap(3,4);return x.Value+x.Tag;", 7, 0];
        yield return ["generic_infer", "var x=(X:7,Y:4);return First(x);", 7, 0];
        yield return ["generic_identity", "var x=Echo((A:3,B:4));return x.A+x.B;", 7, 0];
        yield return ["generic_extension", "var x=(A:7,B:4);return x.Extract();", 7, 0];
        yield return ["order", "int calls=0;var x=(Next(ref calls,3),Next(ref calls,4));return calls+x.Item1+x.Item2;", 41, 0];
        yield return ["declaration", "var (left,right)=Make();return left+right;", 7, 0];
        yield return ["explicit_declaration", "(int left,int right)=Make();return left+right;", 7, 0];
        yield return ["mixed_inference", "(var left,int right)=(3,4);return left+right;", 7, 0];
        yield return ["typed_nullable", "(int? left,int right)=(null,7);return (left??0)+right;", 7, 0];
        yield return ["nested_declaration", "var ((x,y),z)=((3,4),9);return x+y;", 7, 0];
        yield return ["typed_nested", "((int x,int y),var z)=((3,4),9);return x+y;", 7, 0];
        yield return ["discard", "var (_,value)=Make();return value+3;", 7, 0];
        yield return ["declaration_once", "int calls=0;var (left,right)=(Next(ref calls,3),Next(ref calls,4));return calls+left+right;", 41, 0];
        yield return ["declaration_loop", "int sum=0;for(int i=0;i<2;i++){var (left,right)=Make();sum+=left+right;}return sum;", 14, 0];
        yield return ["declaration_convert", "(int left,int right)=((byte)3,(char)4);return left+right;", 7, 0];
        yield return ["discard_existing_name", "int _=3;var (_,tag)=Make();return _+tag;", 7, 0];
        yield return ["typed_discard", "(var _,int tag)=Make();return tag+3;", 7, 0];
        yield return ["own_literal", "var x=(Child:new Leaf{Value=3},Tag:4);return x.Child.Value+x.Tag;", 7, 1];
        yield return ["own_move", "var x=Own();var y=x;return y.Child.Value+y.Tag;", 7, 1];
        yield return ["own_rename", "var x=Own();(Leaf Value,int Code) y=x;return y.Value.Value+y.Code;", 7, 1];
        yield return ["own_extract", "var x=Own();Leaf child=x.Child;return child.Value+x.Tag;", 7, 1];
        yield return ["own_discard", "var (_,tag)=Own();return tag+3;", 7, 1];
        yield return ["own_declaration", "var (child,tag)=Own();return child.Value+tag;", 7, 1];
        yield return ["own_nested", "var ((child,tag),code)=(Own(),7);return child.Value+tag;", 7, 1];
        yield return ["own_generic", "var x=Wrap(new Leaf{Value=3},4);return x.Value.Value+x.Tag;", 7, 1];
        yield return ["own_extension", "Leaf child=(Child:new Leaf{Value=7},Code:4).Extract();return child.Value;", 7, 1];
        yield return ["own_infer", "Leaf x=First((new Leaf{Value=7},4));return x.Value;", 7, 1];
        yield return ["own_array", "(Leaf Child,int Tag)[] x={Own()};return x[0].Child.Value+x[0].Tag;", 7, 2];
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
    [InlineData("var x=(A:3,A:4);return 0;", "SHP3052")]
    [InlineData("(int a,int b)=(X:3,X:4);return a+b;", "SHP3052")]
    [InlineData("(int a,int b)=(Item2:3,Y:4);return a+b;", "SHP3052")]
    [InlineData("var x=(Item2:3,Y:4);return 0;", "SHP3052")]
    [InlineData("var x=(Rest:3,Y:4);return 0;", "SHP3052")]
    [InlineData("(int A,int A) x=(3,4);return 0;", "SHP3052")]
    [InlineData("var x=(3,4);(int,int,int) y=x;return 0;", "SHP3052")]
    [InlineData("var x=(3,4);(byte,byte) y=x;return 0;", "SHP1004")]
    [InlineData("var x=(A:3,B:4);(int X,int Y) y=x;return y.A;", "SHP3003")]
    [InlineData("var x=(A:3,B:4);ref readonly int y=ref x.A;y=7;return 0;", "SHP3006")]
    [InlineData("var x=(new Leaf(),7);var y=x;return x.Item2;", "OWN2001")]
    [InlineData("var x=(new Leaf(),7);Leaf a=x.Item1;Leaf b=x.Item1;return 0;", "OWN2001")]
    [InlineData("int[] a={7};Span<int> b=a;var x=(b,7);return 0;", "SHP3052")]
    [InlineData("var (a,b)=(3,4,5);return 0;", "SHP3052")]
    [InlineData("var (a,a)=(3,4);return 0;", "SHP1003")]
    [InlineData("int a=1;var (a,b)=(3,4);return 0;", "SHP1003")]
    [InlineData("var (a,b)=new Pair{Value=7};return 0;", "SHP3052")]
    [InlineData("var x=(Sink(),7);return 0;", "SHP3052")]
    [InlineData("var (a,b)=(Sink(),7);return 0;", "SHP3052")]
    [InlineData("(Leaf,int) x=default;return 0;", "SHP3005")]
    [InlineData("var x=(new Pair(),4);return x==x?1:0;", "SHP1004")]
    [InlineData("var x=Own();var (a,b)=x;return x.Tag;", "OWN2001")]
    [InlineData("var x=Own();ref Leaf value=ref x.Child;var y=x;return value.Value;", "OWN2002")]
    [InlineData("(int A,int B) x;return x.A;", "SHP2001")]
    [InlineData("int a=3;int b=4;(a,b)=new Pair{Value=7};return 0;", "SHP3052")]
    [InlineData("int _=9;(var a,_)=(3,true);return _;", "SHP1004")]
    [InlineData("int a=9;ref readonly int _=ref a;(_,_)=(3,4);return _;", "SHP3006")]
    [InlineData("if(true)var (a,b)=(3,4);return 0;", "SHP1004")]
    [InlineData("switch(0){case 0:var (a,b)=(3,4);break;}return 0;", "SHP3025")]
    [InlineData("var x=(X:3,Y:4);return Read(in x);", "SHP1004")]
    public void Invalid_or_unsafe_tuples_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("static T Bad<T>((T Value,int Tag) x){T value=x.Value;return x.Value;}", "OWN2001")]
    [InlineData("static Leaf Bad(in (Leaf Child,int Tag) x)=>x.Child;", "OWN2006")]
    public void Open_templates_and_readonly_inputs_cannot_duplicate_tuple_owners(string helper, string code)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", helper));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
    }

    [Theory]
    [InlineData("struct Recursive{public (Recursive Value,int Tag) Item;}")]
    [InlineData("struct Recursive<T>{public (Recursive<T> Value,int Tag) Item;}")]
    public void Recursive_inline_tuple_layouts_are_diagnosed(string declaration)
    {
        var compilation = FrontendTests.Compile(Source("return 0;").Replace("class Leaf", declaration + "class Leaf"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3002");
    }

    [Fact]
    public void Generic_type_fields_and_unmanaged_constraints_keep_tuple_structure()
    {
        var source = Source("Box<int> x=new(){Value=(3,4)};var y=Copy(x.Value);return y.Item1+y.Item2;",
            "static T Copy<T>(T x) where T:unmanaged=>x;")
            .Replace("class Leaf", "struct Box<T>{public (T,int) Value;}class Leaf");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [Fact]
    public void Declaration_discards_are_dropped_before_the_next_statement()
    {
        var compilation = FrontendTests.Compile(Source("var (_,tag)=Own();Leaf value=new Leaf{Value=tag};return value.Value;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(4, result.ExitCode);
        Assert.Equal(new[]{"allocate:Leaf#1","drop:Leaf#1","allocate:Leaf#2","drop:Leaf#2"}, result.Events);
    }

    [Fact]
    public void Layout_is_an_inline_aggregate_without_a_tuple_allocation()
    {
        var compilation = FrontendTests.Compile(Source("(byte First,int Second,bool Flag) x=(3,4,true);return x.First+x.Second;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var tuple = compilation.Hir!.Types.Single(t => t.IsTuple && t.Fields.Count == 3);
        var layout = TargetLayout.Get(tuple);
        Assert.Equal(12, layout.Size);
        Assert.Equal(4, layout.Alignment);
        Assert.Equal(new[]{0,4,8}, layout.Fields.Select(f => f.Offset));
        var result = compilation.InterpretWithResources();
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(7, result.ExitCode);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(c => (string)c[0] is "nested_convert" or "many" or "declaration" or "own_rename" or "own_discard" or "own_generic")
        .SelectMany(c => new[] { false, true }.Select(optimize => c.Append((object)optimize).ToArray()));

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
