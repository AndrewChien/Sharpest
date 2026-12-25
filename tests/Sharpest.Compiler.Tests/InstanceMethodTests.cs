using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class InstanceMethodTests
{
    internal const string AttributeSupport = """
        namespace Sharpest.CompilerServices {
            public sealed class ReadOnlyReceiverAttribute : System.Attribute { }
        }
        """;

    public static IEnumerable<object[]> Values()
    {
        yield return ["class-update", "C c=C.CreateValue(3); c.Add(4); return c.Read();", 7];
        yield return ["struct-update", "S s=new(){X=3}; s.Add(4); return s.Read();", 7];
        yield return ["implicit-method", "C c=C.CreateValue(3); return c.Twice(2);", 7];
        yield return ["shadowed-field", "C c=C.CreateValue(3); return c.Shadow(7)+c.Read();", 10];
        yield return ["in-class", "C c=C.CreateValue(7); return ReadClass(in c);", 7];
        yield return ["in-struct", "S s=new(){X=7}; return ReadStruct(in s);", 7];
        yield return ["ref-class", "C c=C.CreateValue(2); ref int r=ref c.At(); r=7; return c.Read();", 7];
        yield return ["readonly-ref", "C c=C.CreateValue(7); ref readonly int r=ref c.Peek(); return r;", 7];
        yield return ["borrowed-view", "C c=C.CreateValue(0); c.Init(); Span<int> v=c.View(); v[0]=7; return v[0];", 7];
        yield return ["readonly-view", "C c=C.CreateValue(0); c.Init(); ReadOnlySpan<int> v=c.ReadView(); return v[0];", 7];
        yield return ["two-phase-receiver", "C c=C.CreateValue(3); c.Add(c.Read()+1); return c.Read();", 7];
        yield return ["nested-receiver", "Box b=new(){Item=C.CreateValue(3)}; b.Item.Add(4); return b.Item.Read();", 7];
        yield return ["indexed-receiver", "C[] a={C.CreateValue(3)}; a[0].Add(4); return a[0].Read();", 7];
        yield return ["receiver-order", "C[] a={C.CreateValue(3)}; int n=0; a[Next(ref n)].Add(Arg(ref n)); return n*10+a[0].Read();", 127];
        yield return ["temporary-readonly", "return C.CreateValue(7).Read();", 7];
        yield return ["recursive-readonly", "C c=C.CreateValue(7); return c.Recurse(3);", 7];
        yield return ["replace-struct-this", "S s=new(){X=2}; s.Reset(7); return s.Read();", 7];
        yield return ["restore-owned-field", "C c=C.CreateValue(0); c.Init(); return c.Replace()+c.ReadView()[0];", 18];
        yield return ["receiver-last-use", "C c=C.CreateValue(0); c.Init(); ReadOnlySpan<int> v=c.ReadView(); int n=v[0]; c.Add(n); return c.Read();", 7];
        yield return ["builtin-name", "C c=C.CreateValue(7); return c.Slice();", 7];
        yield return ["receiver-or-parameter", "C c=C.CreateValue(3); int other=7; ref readonly int r=ref c.Pick(in other,false); return r;", 7];
        yield return ["receiver-or-parameter-self", "C c=C.CreateValue(7); int other=3; ref readonly int r=ref c.Pick(in other,true); return r;", 7];
    }

    internal static string Source(string body) => """
        using System;
        using Sharpest.CompilerServices;
        class C {
            public int X;
            private int[] data;
            public void Add(int n) { X+=n; }
            [ReadOnlyReceiver] public int Read() => X;
            public int Twice(int n) { Add(n); this.Add(n); return Read(); }
            [ReadOnlyReceiver] public int Shadow(int X) => X+this.X-3;
            public ref int At() => ref X;
            [ReadOnlyReceiver] public ref readonly int Peek() => ref X;
            public void Init() { data=new[]{7}; }
            public Span<int> View() => data;
            [ReadOnlyReceiver] public ReadOnlySpan<int> ReadView() => data;
            [ReadOnlyReceiver] public int Recurse(int n) => n==0 ? Read() : Recurse(n-1);
            public int Replace() { int[] old=data; data=new[]{11}; return old[0]; }
            [ReadOnlyReceiver] public int Slice() => X;
            [ReadOnlyReceiver] public ref readonly int Pick(in int other,bool self) => ref(self?ref X:ref other);
            public static C Create() => CreateValue(7);
            public static C CreateValue(int n) => new(){X=n,data=new int[0]};
        }
        struct S {
            public int X;
            public void Add(int n) { this.X+=n; }
            [ReadOnlyReceiver] public int Read() => X;
            public void Reset(int n) { this=new(){X=n}; }
        }
        class Box { public C Item; }
        static class Program {
            static int ReadClass(in C c) => c.Read();
            static int ReadStruct(in S s) => s.Read();
            static int Next(ref int n) { n=n*10+1; return 0; }
            static int Arg(ref int n) { n=n*10+2; return 4; }
            public static int Main() { BODY }
        }
        """.Replace("BODY", body);

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_match_actual_CSharp_and_Hir(string name, string body, int expected)
    {
        _=name;
        var source=Source(body);
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(expected,CSharpDifferentialTests.ExecuteCSharp(source,AttributeSupport));
        var result=compilation.InterpretWithResources();
        Assert.Equal(expected,result.ExitCode);
        Assert.Equal(result.AllocationCount,result.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_values_match(bool optimize)
    {
        using var directory=new TestDirectory();
        foreach(var test in Values())
        {
            var compilation=FrontendTests.Compile(Source((string)test[1]));
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,test[0]+".exe"),optimize);
            var result=await ProcessRunner.RunAsync(build.ExecutablePath,[]);
            Assert.Equal((int)test[2],result.ExitCode);
            Assert.Empty(result.StandardError);
        }
    }

    [Theory]
    [InlineData("[ReadOnlyReceiver] public void Bad() { X++; }","SHP3006")]
    [InlineData("[ReadOnlyReceiver] public void Bad() { Add(1); }","SHP3006")]
    [InlineData("[ReadOnlyReceiver] public void Bad() { data[0]++; }","SHP3006")]
    [InlineData("[ReadOnlyReceiver] public Span<int> Bad() => data;","SHP3006")]
    [InlineData("[ReadOnlyReceiver] public int[] Bad() => data;","OWN2006")]
    [InlineData("public int[] Bad() => data;","OWN2001")]
    [InlineData("public void Bad() { this=new(){X=7}; }","SHP3004")]
    [InlineData("public void Bad() { ref C c=ref this; }","SHP3006")]
    [InlineData("public ref C Bad() => ref this;","SHP3006")]
    [InlineData("[ReadOnlyReceiver] public static int Bad() => 0;","SHP0002")]
    [InlineData("[ReadOnlyReceiver,ReadOnlyReceiver] public int Bad() => 0;","SHP0002")]
    [InlineData("[ReadOnlyReceiver(1)] public int Bad() => 0;","SHP0002")]
    [InlineData("[Other.ReadOnlyReceiver] public int Bad() => 0;","SHP0002")]
    [InlineData("[return:ReadOnlyReceiver] public int Bad() => 0;","SHP0002")]
    public void Invalid_receiver_contract_is_rejected(string method,string code)
    {
        var source=Source("return 0;").Replace("public static C Create()",method+"\npublic static C Create()");
        var compilation=FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code==code);
    }

    [Theory]
    [InlineData("C c=C.CreateValue(1); ReadOnlySpan<int> v=c.ReadView(); c.Init(); return v[0];")]
    [InlineData("C c=C.CreateValue(1); ref int r=ref c.At(); c.Add(2); return r;")]
    [InlineData("C c=C.CreateValue(1); c.Add(Write(ref c)); return c.Read();")]
    [InlineData("ReadOnlySpan<int> v=C.CreateValue(1).ReadView(); return v.Length;")]
    [InlineData("C c=C.CreateValue(1); int other=7; ref readonly int r=ref c.Pick(in other,true); c.Add(1); return r;")]
    public void Overlapping_receiver_loans_are_rejected(string body)
    {
        var source=Source(body).Replace("static int ReadClass", "static int Write(ref C c) { c.X++; return c.X; } static int ReadClass");
        Assert.False(FrontendTests.Compile(source).Success);
    }

    [Theory]
    [InlineData("return C.Read();","SHP1004")]
    [InlineData("C c=C.CreateValue(1); return c.Create().Read();","SHP1004")]
    [InlineData("return C.CreateValue(1).Twice(3);","SHP3004")]
    [InlineData("C c=C.CreateValue(1); return c.Read(1);","SHP1004")]
    [InlineData("C c=C.CreateValue(1); c.Add(); return 0;","SHP1004")]
    [InlineData("return this.X;","SHP1002")]
    [InlineData("C c=C.CreateValue(1); return c.Read<int>();","SHP0002")]
    public void Invalid_calls_are_rejected(string body,string code) => Assert.Contains(
        FrontendTests.Compile(Source(body)).Diagnostics,d=>d.Code==code);

    [Fact]
    public void Private_method_and_static_class_rules_are_preserved()
    {
        Assert.Contains(FrontendTests.Compile(Source("C c=C.CreateValue(1); return c.Read();").Replace("public int Read()","private int Read()")).Diagnostics,d=>d.Code=="SHP1006");
        Assert.Contains(FrontendTests.Compile("static class Program { int F()=>0; static int Main()=>0; }").Diagnostics,d=>d.Code=="SHP0002");
    }

    [Fact]
    public void Receiver_is_not_a_C_ABI_parameter()
    {
        var compilation=FrontendTests.Compile(Source("return 0;"));
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<ArgumentException>(()=>compilation.EmitLibraryLlvm([new("read","C.Read")]));
        Assert.Equal(ParameterMode.In,compilation.Hir!.Functions.Single(f=>f.Symbol.FullName=="C.Read").Symbol.Receiver!.Mode);
        Assert.Equal(ParameterMode.Ref,compilation.Hir.Functions.Single(f=>f.Symbol.FullName=="C.Add").Symbol.Receiver!.Mode);
    }

    [Theory]
    [InlineData("Sharpest.CompilerServices.ReadOnlyReceiver")]
    [InlineData("global::Sharpest.CompilerServices.ReadOnlyReceiverAttribute")]
    public void Fully_qualified_protocol_attributes_are_supported(string name)
    {
        var source="class C { public int X; ["+name+"] public int Read()=>X; } static class Program { static int Main() { C c=new(){X=7}; return c.Read(); } }";
        var compilation=FrontendTests.Compile(source);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(7,compilation.Interpret());
    }

    [Fact]
    public void Unimported_short_attribute_is_rejected() => Assert.Contains(
        FrontendTests.Compile("class C { [ReadOnlyReceiver] int Read()=>0; } static class Program { static int Main()=>0; }").Diagnostics,
        d=>d.Code=="SHP0002");

    [Fact]
    public void Readonly_receiver_diagnostic_keeps_call_site_location()
    {
        const string source="class C { public void Write() {} }\nstatic class Program {\n static void Read(in C c) {\n  c.Write();\n }\n static int Main()=>0;\n}";
        var compilation=Compilation.Create(new SourceFile("receiver.sp",source));
        var diagnostic=Assert.Single(compilation.Diagnostics,d=>d.Code=="SHP3006");
        Assert.Equal(new SourceLocation("receiver.sp",4,3),diagnostic.Location);
    }

    [Theory]
    [InlineData("namespace Sharpest { namespace CompilerServices { class C { [ReadOnlyReceiver] int Read()=>0; } } }",true)]
    [InlineData("namespace Other { namespace Sharpest.CompilerServices { class C { [ReadOnlyReceiver] int Read()=>0; } } }",false)]
    public void Short_protocol_name_uses_the_complete_enclosing_namespace(string declaration,bool valid)
    {
        var compilation=FrontendTests.Compile(declaration+" static class Program { static int Main()=>0; }");
        Assert.Equal(valid,compilation.Success);
        if(!valid) Assert.Contains(compilation.Diagnostics,d=>d.Code=="SHP0002");
    }
}
