using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PropertyDeconstructionTests
{
    private const string Types = """
        interface I{int X{set;}int Y{set;}}
        class Leaf{public int Number;}
        struct S:I{
            public int A;public int B;
            public int X{get=>Program.Crash();set{A=value;value=99;}}
            public int Y{set=>B=value;}
            public int this[int row,int col]{set=>B=row*10+col+value;}
            public int this[short key]{set=>B=key+value;}
            public int this[int key]{set=>B=100+value;}
            public void Deconstruct(out int first,out int second){first=3;second=4;}
        }
        class C:I{
            public int A;public int B;public Leaf? Stored;
            public int X{get=>Program.Crash();set{A=value;value=99;}}
            public int Y{set=>B=value;}
            public Leaf Owned{set=>Stored=value;}
        }
        """;
    private static string Source(string body, string types = "", string methods = "") =>
        "using System;using System.Collections.Generic;"+Types+types+
        "static class Program{public static int Crash(){int zero=0;return 1/zero;}"+
        "static int Mark(ref int trace,int value){trace=trace*10+value;return value;}"+
        methods+"public static int Main(){"+body+"}}";
    private static object[] Case(string name, string body, int allocations = 0, string types = "", string methods = "") =>
        [name, Source(body, types, methods), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("same_class", "C c=new();(c.X,c.Y)=(3,4);return c.A+c.B;", 1);
        yield return Case("same_struct", "S s=new();(s.X,s.Y)=(3,4);return s.A+s.B;");
        yield return Case("mixed_field", "C c=new();(c.X,c.B)=(3,4);return c.A+c.B;", 1);
        yield return Case("field_first", "C c=new();(c.A,c.Y)=(3,4);return c.A+c.B;", 1);
        yield return Case("duplicate_result", "C c=new();var result=((c.X,c.X)=(3,4));return c.A==4?result.Item1+result.Item2:0;", 1);
        yield return Case("nested_declaration", "S s=new();(s.X,(var ignored,s.Y))=(3,(9,4));return ignored==9?s.A+s.B:0;");
        yield return Case("receiver_order", "S[] data=new S[1];int trace=0;(data[Mark(ref trace,1)-1].X,data[Mark(ref trace,2)-2].Y)=(Mark(ref trace,3),Mark(ref trace,4));return trace==1234?data[0].A+data[0].B:0;", 1);
        yield return Case("named_indices", "S s=new();int trace=0;(s[col:Mark(ref trace,1),row:Mark(ref trace,2)],s.X)=(Mark(ref trace,3),Mark(ref trace,4));return trace==1234&&s.B==24&&s.A==4?7:0;");
        yield return Case("index_overload", "S s=new();int unused=0;(s[(short)3],unused)=(4,9);return s.B;");
        yield return Case("owned_value", "C c=new();int unused=0;(c.Owned,unused)=(new Leaf{Number=7},9);return ((Leaf)c.Stored).Number;", 2);
        yield return Case("owned_indices", "Keyed c=new();(c[new Leaf{Number=1}],c[new Leaf{Number=2}])=(2,2);return c.Stored;", 2,
            "struct Keyed{public int Stored;public int this[Leaf key]{set=>Stored+=key.Number+value;}}");
        yield return Case("borrowed_index", "int[] data={3};Keyed c=new();int unused=0;(c[data.AsSpan()],unused)=(4,9);return c.Stored;", 1,
            "struct Keyed{public int Stored;public int this[ReadOnlySpan<int> key]{set=>Stored=key[0]+value;}}");
        yield return Case("temporary_borrowed_index", "Keyed c=new();int unused=0;(c[new int[]{3}.AsSpan()],unused)=(4,9);return c.Stored;", 1,
            "struct Keyed{public int Stored;public int this[ReadOnlySpan<int> key]{set=>Stored=key[0]+value;}}");
        yield return Case("interface_struct", "S s=new();Write(ref s);return s.A+s.B;", methods:
            "static void Write<T>(ref T s)where T:I{(s.X,s.Y)=(3,4);}");
        yield return Case("interface_class", "C c=new();Write(ref c);return c.A+c.B;", 1, methods:
            "static void Write<T>(ref T c)where T:I{(c.X,c.Y)=(3,4);}");
        yield return Case("interface_auto", "Auto c=new();Write(ref c);return c.X+c.Y;", types:
            "struct Auto:I{public int X{get;set;}public int Y{get;set;}}", methods:
            "static void Write<T>(ref T c)where T:I{(c.X,c.Y)=(3,4);}");
        yield return Case("interface_index", "Keyed c=new();int trace=0;Write(ref c,ref trace);return trace==1234&&c.Stored==24&&c.Other==4?7:0;", types:
            "interface J{int this[int row,int col]{set;}int Value{set;}}struct Keyed:J{public int Stored;public int Other;public int this[int renamedRow,int renamedCol]{set=>Stored=renamedRow*10+renamedCol+value;}public int Value{set=>Other=value;}}", methods:
            "static void Write<T>(ref T c,ref int trace)where T:J{(c[col:Mark(ref trace,1),row:Mark(ref trace,2)],c.Value)=(Mark(ref trace,3),Mark(ref trace,4));}");
        yield return Case("interface_owned", "Owned c=new();Write(ref c,new Leaf{Number=3},new Leaf{Number=4});return ((Leaf)c.A).Number+((Leaf)c.B).Number;", 2, types:
            "interface J<V>{V X{set;}V Y{set;}}struct Owned:J<Leaf>{public Leaf? A;public Leaf? B;public Leaf X{set=>A=value;}public Leaf Y{set=>B=value;}}", methods:
            "static void Write<T,V>(ref T c,V first,V second)where T:J<V>{(c.X,c.Y)=(first,second);}");
        yield return Case("static_interface", "return Write<Static>();", types:
            "interface J{static abstract int X{set;}static abstract int Y{set;}}struct Static:J{public static int X{set{if(value!=3)_=Program.Crash();value=99;}}public static int Y{set{if(value!=4)_=Program.Crash();}}}", methods:
            "static int Write<T>()where T:J{var result=((T.X,T.Y)=(3,4));return result.Item1+result.Item2;}");
        yield return Case("deconstruct", "S s=new();S input=new();(s.X,s.Y)=input;return s.A+s.B;");
        yield return Case("init_constructor", "Initialized s=new(9);return s.A+s.B;", types:
            "struct Initialized{public int A;public int B;public int X{init=>A=value;}public int Y{init=>B=value;}public Initialized(int ignored){A=0;B=0;(X,Y)=(3,4);}}");
        yield return Case("property_then_owner", "C c=new();(c.X,c)=(3,new C{A=7});return c.A;", 2);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Setters_preserve_csharp_values_order_and_resource_counts(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Invalid()
    {
        yield return [Source("C c=new();int other=0;(c.X,other)=(Replace(ref c),4);return 0;", methods:
            "static int Replace(ref C c){c=new();return 3;}"), "OWN2002"];
        yield return [Source("C c=new();(c,c.X)=(new C(),7);return 0;"), "OWN2002"];
        yield return [Source("C[] data={new C()};(data[0],data[0].X)=(new C(),7);return 0;"), "OWN2002"];
        yield return [Source("Parent p=new(){Child=new C()};(p.Change,p.Child.X)=(1,7);return 0;",
            "class Parent{public C Child;public int Change{set=>Child=new C();}}"), "OWN2002"];
        yield return [Source("Parent p=new(){Child=new C()};(p.Child,p.Child.X)=(new C(),7);return 0;",
            "class Parent{public C Child;}"), "OWN2002"];
        yield return [Source("Parent p=new(){Data=new int[1]};(p.Change,p.Data[0])=(1,7);return 0;",
            "class Parent{public int[] Data;public int Change{set=>Data=new int[1];}}"), "OWN2002"];
        yield return [Source("List<S> data=new(1){new S()};int other=0;(data[0].X,other)=(Grow(ref data),4);return 0;", methods:
            "static int Grow(ref List<S> data){data.Add(new S());return 3;}"), "OWN2002"];
        yield return [Source("C c=new();Leaf leaf=new();int other=0;(c.Owned,other)=(leaf,4);return leaf.Number;"), "OWN2001"];
        yield return [Source("C c=new();int other=0;var result=((c.Owned,other)=(new Leaf(),4));return 0;"), "SHP3052"];
        yield return [Source("Initialized c=new();int other=0;(c.Value,other)=(3,4);return 0;",
            "struct Initialized{public int Value{init{}}}"), "SHP3051"];
        yield return [Source("Private c=new();int other=0;(c.Value,other)=(3,4);return 0;",
            "struct Private{public int Value{get=>0;private set{}}}"), "SHP1006"];
        yield return [Source("return 0;", methods:"static void Bad<T>(in T c)where T:I{int other=0;(c.X,other)=(3,4);}"), "SHP3006"];
        yield return [Source("return 0;", "interface ReadOnly{int Value{get;}}", "static void Bad<T>(ref T c)where T:ReadOnly{int other=0;(c.Value,other)=(3,4);}"), "SHP3004"];
        yield return [Source("C c=new();S s=new();(c.X,s[Replace(ref c)])=(3,4);return 0;", methods:
            "static int Replace(ref C c){c=new();return 1;}"), "OWN2002"];
        yield return [Source("Parent p=new(){Child=new C()};(p.Change,p.Child.A)=(1,7);return 0;",
            "class Parent{public C Child;public int Change{set=>Child=new C();}}"), "OWN2002"];
        yield return [Source("C c=new();S s=new();(c,c.A,s.X)=(new C(),7,3);return 0;"), "OWN2002"];
        yield return [Source("int[] data={3};Keyed c=new();(data,c[data.AsSpan()])=(new int[1],4);return 0;",
            "struct Keyed{public int this[ReadOnlySpan<int> key]{set{}}}"), "OWN2002"];
    }

    [Theory] [MemberData(nameof(Invalid))]
    public void Invalid_targets_and_invalidated_captures_are_rejected(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Every_conversion_finishes_before_the_first_setter()
    {
        var source = Source("Target c=new();(c.Value,c.Value)=(new Input{Number=3},new Input{Number=4});return 0;",
            "struct Input{public int Number;public static implicit operator int(Input input)=>input.Number==4?checked(int.MaxValue+input.Number):input.Number;}struct Target{public int Value{set=>_=Program.Crash();}}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("溢出", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Release_native_captured_setters_and_panics(bool panic)
    {
        var source = panic ? Source("S s=new();(s.X,s.Y)=(3,Crash());return 0;")
            : Source("C c=new();S[] data=new S[1];int trace=0;(data[Mark(ref trace,1)-1].X,c.Owned)=(Mark(ref trace,3),new Leaf{Number=4});Write(ref data[0]);Keyed keyed=new();int ignored=0;(keyed[new int[]{3}.AsSpan()],ignored)=(4,9);return trace==13&&keyed.Stored==7?data[0].A+((Leaf)c.Stored).Number:0;",
                types:"struct Keyed{public int Stored;public int this[ReadOnlySpan<int> key]{set=>Stored=key[0]+value;}}",
                methods:"static void Write<T>(ref T s)where T:I{(s.X,s.Y)=(3,4);}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "deconstruction.exe"), optimize:true);
        Assert.Equal(panic ? 70 : 7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
