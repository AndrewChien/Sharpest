using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SizeOfTests
{
    private static Compilation Compile(string source)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        return compilation;
    }

    private static bool CSharpAccepts(string source) => !CSharpCompilation.Create("SizeOfReference",
        [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true))
        .GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);

    [Theory]
    [InlineData("bool", 1)] [InlineData("byte", 1)] [InlineData("sbyte", 1)]
    [InlineData("short", 2)] [InlineData("ushort", 2)] [InlineData("char", 2)] [InlineData("int", 4)]
    public void Primitive_sizes_are_safe_constants(string keyword, int expected)
    {
        var source = $"static class Program{{const int Size=sizeof({keyword});static int Read(int n=sizeof({keyword}))=>n;" +
            $"static int Main(){{const byte n=sizeof({keyword});return Size+Read()+n;}}}}";
        var compilation = Compile(source);
        Assert.Equal(expected * 3, compilation.Interpret());
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("sbyte", 1)] [InlineData("byte", 1)] [InlineData("short", 2)]
    [InlineData("ushort", 2)] [InlineData("int", 4)]
    public void Enum_sizes_are_safe_constants_and_can_initialize_their_own_members(string underlying, int expected)
    {
        var source = $"enum E:{underlying}{{Width=sizeof(E)}}static class Program{{const int Size=sizeof(E);" +
            "static int Read(int n=sizeof(E))=>n;static int Main(){const byte n=sizeof(E);return Size+Read()+n+(int)E.Width;}}";
        var compilation = Compile(source);
        Assert.Equal(expected * 4, compilation.Interpret());
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Shared()
    {
        object[] Case(string name, string body, string members = "", string declarations = "", string modifier = "") =>
            [name, declarations + $"static {modifier}class Program{{static int Main(){{" + body + "}" + members + "}"];
        yield return Case("alias_constants", "const int n=sizeof(I);return n+sizeof(C);", declarations:"using I=int;using C=char;");
        yield return Case("enum_initializer", "return (int)E.Value;", declarations:"enum E:short{Value=sizeof(short)*8}");
        yield return Case("patterns", "int n=sizeof(int);return n switch{sizeof(byte)=>0,sizeof(int)=>7,_=>1};");
        yield return Case("checked", "return checked(sizeof(int)*sizeof(short));");
        yield return Case("stackalloc", "System.Span<byte> data=stackalloc byte[sizeof(int)*3];return data.Length;");
        yield return Case("enums", "unsafe{return sizeof(A)+sizeof(B)+sizeof(C)+sizeof(D)+sizeof(E);}",
            declarations:"enum A:sbyte{V=-1}enum B:byte{V=1}enum C:short{V=-1}enum D:ushort{V=1}enum E{V=1}");
        yield return Case("aggregate_padding", "unsafe{return sizeof(Packet);}",
            declarations:"struct Packet{public byte First;public short Code;public int Last;}");
        yield return Case("nested_layout", "unsafe{return sizeof(Outer);}",
            declarations:"struct Inner{public byte First;public short Second;}struct Outer{public byte First;public Inner Inner;public bool Last;}");
        yield return Case("record", "unsafe{return sizeof(Pair);}", declarations:"readonly record struct Pair(byte First,int Last);");
        yield return Case("tuple", "unsafe{return sizeof((byte First,int Last));}");
        yield return Case("type_context", "int Packet=3;unsafe{return sizeof(Packet)+Packet;}", declarations:"struct Packet{public int Value;}");
        yield return Case("method_context", "return Read();", "static unsafe int Read()=>sizeof(Packet);", "struct Packet{public short Value;}");
        yield return Case("type_unsafe_context", "return sizeof(Packet);", declarations:"struct Packet{public int Value;}", modifier:"unsafe ");
        yield return Case("local_context", "unsafe int Read()=>sizeof(Packet);return Read();", declarations:"struct Packet{public int Value;}");
        yield return Case("outer_unsafe_local", "unsafe{int Read()=>sizeof(Packet);return Read();}", declarations:"struct Packet{public int Value;}");
        yield return Case("lambda_context", "unsafe{System.Func<int> read=()=>sizeof(Packet);return read();}", declarations:"struct Packet{public int Value;}");
        yield return Case("generic_unmanaged", "return Size<byte>()+Size<short>()+Size<Packet>();",
            "static unsafe int Size<T>()where T:unmanaged=>sizeof(T);", "struct Packet{public byte First;public int Last;}");
        yield return Case("generic_unconstrained", "return Size<int>()+Size<bool>()+Size<Packet>();",
            "static unsafe int Size<T>()=>sizeof(T);", "struct Packet{public short Value;}");
        yield return Case("generic_nonconstant", "return Size<int>();",
            "static unsafe int Size<T>(){byte size=(byte)sizeof(T);return Pick(sizeof(T))+size;}static int Pick(int n)=>7;static int Pick(byte n)=>1;");
        yield return Case("generic_struct", "return Size<byte>()+Size<int>();",
            "static unsafe int Size<T>()where T:unmanaged=>sizeof(Box<T>);", "struct Box<T>where T:unmanaged{public byte Tag;public T Value;}");
        yield return Case("generic_member", "Box<int> value=default;return value.Size();", declarations:
            "struct Box<T>where T:unmanaged{public byte Tag;public T Value;public unsafe int Size()=>sizeof(Box<T>);}");
        yield return Case("no_construction", "unsafe{return sizeof(Packet);}", declarations:
            "struct Packet{public int Value;public Packet(){Value=1/Zero();}static int Zero()=>0;}");
        yield return Case("owner_handle", "unsafe{return sizeof(Owner);}", declarations:"class Owner{public int Value;}");
        yield return Case("class_constrained", "return Size<Owner>();", "static unsafe int Size<T>()where T:class=>sizeof(T);",
            "class Owner{public int Value;}");
        yield return Case("closed_alias", "unsafe{return sizeof(Alias);}", declarations:"using Alias=Packet;struct Packet{public byte Tag;public int Value;}");
        yield return Case("property_context", "return Size;", "static unsafe int Size=>sizeof(Packet);", "struct Packet{public int Value;}");
        yield return Case("branch_assignment", "int n;unsafe{n=sizeof(Packet);}return n;", declarations:"struct Packet{public int Value;}");
    }

    [Theory] [MemberData(nameof(Shared))]
    public void Shared_layouts_and_contexts_match_fixed_csharp(string name, string source)
    {
        _ = name;
        var expected = CSharpDifferentialTests.ExecuteCSharp(source, allowUnsafe: true);
        var compilation = Compile(source);
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("struct Empty{}", "Empty", 0)]
    [InlineData("", "string", 16)]
    [InlineData("", "int[]", 16)]
    [InlineData("", "System.Span<int>", 16)]
    [InlineData("", "System.Collections.Generic.List<int>", 16)]
    [InlineData("struct Owned{public string Text;public byte Tag;}", "Owned", 24)]
    [InlineData("", "bool?", 1)]
    public void Sharpest_representations_use_the_existing_target_layout(string declaration, string type, int expected)
    {
        var compilation = Compile(declaration + "static class Program{static unsafe int Main()=>sizeof(" + type + ");}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        var query = Assert.Single(compilation.Lir!.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirSizeOf>());
        Assert.Equal(expected, TargetLayout.Get(query.OperandType).Size);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("struct Packet{public int Value;}", "static int Main()=>sizeof(Packet);")]

    [InlineData("", "static int Size<T>()where T:unmanaged=>sizeof(T);static int Main()=>Size<int>();")]
    [InlineData("", "static int Size<T>()=>sizeof(T);static int Main()=>0;")]
    [InlineData("struct Packet{public int Value;}", "static int Main(){unsafe{int n=0;}return sizeof(Packet);}")]
    [InlineData("struct Packet{public int Value;}", "static unsafe int Safe()=>sizeof(Packet);static int Main()=>sizeof(Packet);")]
    public void Nonconstant_queries_require_a_lexical_unsafe_context(string declaration, string members)
    {
        var source = declaration + "static class Program{" + members + "}";
        Assert.False(CSharpAccepts(source));
        Assert.Contains(FrontendTests.Compile(source).Diagnostics, d => d.Code == "SHP3067");
    }

    [Theory]
    [InlineData("struct Packet{public int Value;}", "static unsafe int Main(){const int n=sizeof(Packet);return n;}")]

    [InlineData("", "static unsafe int Size<T>(){const int n=sizeof(T);return n;}static int Main()=>Size<int>();")]
    [InlineData("", "static unsafe int Size<T>(){byte n=sizeof(T);return n;}static int Main()=>Size<int>();")]
    [InlineData("struct Packet{public int Value;}", "static unsafe int Read(int n=sizeof(Packet))=>n;static int Main()=>Read();")]
    [InlineData("struct Packet{public int Value;}", "static unsafe int Main(){byte n=sizeof(Packet);return n;}")]
    [InlineData("struct Packet{public int Value;}", "static unsafe int Main(){int n=0;return n switch{sizeof(Packet)=>1,_=>0};}")]
    public void Backend_folding_does_not_make_struct_or_parameter_queries_language_constants(string declaration, string members)
    {
        var source = declaration + "static class Program{" + members + "}";
        Assert.False(CSharpAccepts(source));
        Assert.False(FrontendTests.Compile(source).Success);
    }

    [Fact]
    public void Private_enum_access_is_checked_even_when_only_its_size_is_used()
    {
        const string source = "class Host{enum Hidden:short{Value=1}}static class Program{static int Main()=>sizeof(Host.Hidden);}";
        Assert.False(CSharpAccepts(source));
        Assert.Contains(FrontendTests.Compile(source).Diagnostics, d => d.Code == "SHP1006");
    }

    [Theory]
    [InlineData("void")] [InlineData("Missing")] [InlineData("Program")]
    public void Types_without_a_value_layout_are_rejected(string type)
    {
        var source = "static class Program{static unsafe int Main()=>sizeof(" + type + ");}";
        // Roslyn permits sizeof(static class) with a managed-type warning;
        // Sharpest static containers have no value representation.
        Assert.Equal(type == "Program", CSharpAccepts(source));
        Assert.False(FrontendTests.Compile(source).Success);
    }

    [Fact]
    public void Unsafe_blocks_keep_definite_assignment_and_owner_checks()
    {
        var unassigned = FrontendTests.Compile("static class Program{static int Main(){unsafe{int n;return n+sizeof(int);}}}");
        Assert.Contains(unassigned.Diagnostics, d => d.Code == "SHP2001");
        var moved = FrontendTests.Compile("class Owner{public int Value;}static class Program{static int Take(Owner value)=>value.Value;static int Main(){unsafe{Owner value=new(){Value=7};int n=Take(value);return value.Value+n+sizeof(Owner);}}}");
        Assert.False(moved.Success);
        Assert.Contains(moved.Diagnostics, d => d.Code.StartsWith("OWN", StringComparison.Ordinal) || d.Code.StartsWith("SHP4", StringComparison.Ordinal));
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_queries_use_concrete_layouts_without_allocating_values(bool optimize)
    {
        var source = "using System;enum Code:short{Ready=1}struct Packet{public byte Tag;public int Value;}" +
            "struct Empty{}class Owner{public int Value;}static unsafe class Program{" +
            "static int Size<T>()=>sizeof(T);static int Main(){" +
            "return sizeof(Code)==2&&Size<Packet>()==8&&Size<Empty>()==0&&Size<Owner>()==8&&" +
            "Size<string>()==16&&Size<bool?>()==1&&sizeof(Span<Packet>)==16?0:1;}}";
        var compilation = Compile(source);
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "sizeof.exe"), optimize: optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(built.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
