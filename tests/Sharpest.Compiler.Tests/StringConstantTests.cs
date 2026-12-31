using System.Runtime.InteropServices;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class StringConstantTests
{
    private const string Words = "static class Words{public const string Prefix=\"A\", Wide=\"中\"; public const bool Choose=true;}";
    private static string Source(string body, string declarations = "", string members = "") =>
        "using System; using System.Collections.Generic; " + Words + declarations +
        " static class Program{static string Take(string text)=>text; static bool Read(in string text)=>text==\"A\"; " + members +
        "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Texts()
    {
        yield return ["empty", "\"\"", ""];
        yield return ["unicode", "\"A中😀\"", "A中😀"];
        yield return ["nul", "\"A\\0中\\0\"", "A\0中\0"];
        yield return ["surrogate_pair", "\"\\ud83d\\ude00\"", "😀"];
        yield return ["verbatim", "@\"A\\B\"\"C\"", "A\\B\"C"];
        yield return ["raw", "\"\"\"A\\B\"\"\"", "A\\B"];
        yield return ["references", "Words.Prefix+Words.Wide+\"😀\"", "A中😀"];
        yield return ["cast", "(string)(Words.Prefix+Words.Wide)", "A中"];
        yield return ["conditional", "Words.Choose?Words.Prefix:Words.Wide", "A"];
        yield return ["string_equality_condition", "Words.Prefix==\"A\"?Words.Wide:Words.Prefix", "中"];
        yield return ["interpolation", "$\"{Words.Prefix}:{Words.Wide}\"", "A:中"];
        yield return ["nested_interpolation", "$\"<{(Words.Choose?Words.Prefix:Words.Wide)}>\"", "<A>"];
        yield return ["escaped_braces", "$\"{{{Words.Prefix}}}\"", "{A}"];
        yield return ["raw_interpolation", "$\"\"\"<{Words.Wide}>\"\"\"", "<中>"];
        yield return ["checked", "checked(Words.Prefix+Words.Wide)", "A中"];
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void Local_and_member_constants_match_csharp_without_owning_a_buffer(string name, string expression, string expected)
    {
        _ = name;
        var quoted = SymbolDisplay.FormatLiteral(expected, quote: true);
        foreach (bool member in new[] { false, true })
        {
            var body = (member ? "" : "const string Value="+expression+";")+
                "string first=Take(Value),second=Take(Value); return first=="+quoted+"&&second=="+quoted+"&&Value=="+quoted+"?7:0;";
            var source = Source(body, members: member ? "const string Value="+expression+";" : "");
            Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
            var compilation = FrontendTests.Compile(source);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(0, result.AllocationCount);
            Assert.Equal(0, result.DropCount);
        }
    }

    public static IEnumerable<object[]> Contexts()
    {
        yield return ["chain", "const string A=\"A\",B=A+\"B\",C=$\"<{B}>\"; return C==\"<AB>\"?7:0;", "", "", 0];
        yield return ["forward", "return Text.Value==\"AB\"?7:0;", "class Text{public const string Value=Tail+\"B\"; const string Tail=Words.Prefix;}", "", 0];
        yield return ["generic", "return Text<int>.Value==\"AB\"?7:0;", "static class Text<T>{public const string Value=Words.Prefix+\"B\";}", "", 0];
        yield return ["shadow", "const string Value=\"A\"; return Value==\"A\"?7:0;", "", "const string Value=\"B\";", 0];
        yield return ["equality", "const string Value=Words.Prefix; const bool Equal=Value==\"A\",Different=Value!=Words.Wide; return Equal&&Different?7:0;", "", "", 0];
        yield return ["array", "const string Value=Words.Prefix; string[] items={Value,Value}; return items[0]==items[1]?7:0;", "", "", 1];
        yield return ["list", "const string Value=Words.Prefix; List<string> items=new(2){Value,Value}; return items[0]==items[1]?7:0;", "", "", 1];
        yield return ["initializer", "Box value=new(); return value.Text==\"A\"?7:0;", "class Box{public const string Seed=Words.Prefix; public string Text=Seed;}", "", 1];
        yield return ["constructor_default", "Box value=new(); return value.Text==\"A\"?7:0;", "class Box{public string Text; public Box(string text=Words.Prefix){Text=text;}}", "", 1];
        yield return ["method_default", "return Get()==\"AB\"?7:0;", "", "static string Get(string text=Words.Prefix+\"B\")=>text;", 0];
        yield return ["record_default", "Row value=new(0); return value.Text==\"A\"?7:0;", "readonly record struct Row(int Anchor,string Text=Words.Prefix);", "", 0];
        yield return ["nullable_default", "string? value=Get(); return value switch { string text=>text==\"A\"?7:0, null=>0 };", "", "static string? Get(string? text=Words.Prefix)=>text;", 0];
        yield return ["implicit_in", "const string Value=Words.Prefix; return Read(Value)?7:0;", "", "", 0];
        yield return ["append", "const string Value=Words.Prefix; string text=Value; text+=\"B\"; return text==\"AB\"&&Value==\"A\"?7:0;", "", "", 1];
        yield return ["runtime_interpolation", "const string Value=Words.Prefix; int number=7; string text=$\"{Value}:{number}\"; return text==\"A:7\"?7:0;", "", "", 1];
    }

    [Theory]
    [MemberData(nameof(Contexts))]
    public void Constant_uses_preserve_values_and_resource_rules(string name, string body, string declarations, string members, int allocations)
    {
        _ = name;
        var source = Source(body, declarations, members);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    [Theory]
    [InlineData("string variable=\"A\"; const string Value=variable; return 0;", "SHP1004")]
    [InlineData("const string Value=Take(\"A\"); return 0;", "SHP1004")]
    [InlineData("const string Value=true?\"A\":Take(\"B\"); return 0;", "SHP1004")]
    [InlineData("const string Value=$\"{7}\"; return 0;", "SHP1004")]
    [InlineData("const string Value=$\"{'a'}\"; return 0;", "SHP1004")]
    [InlineData("const string Value=$\"{Words.Prefix,3}\"; return 0;", "SHP3030")]
    [InlineData("const string Value=\"A\"; Value=\"B\"; return 0;", "SHP3004")]
    [InlineData("const string Value=\"A\"; Value+=\"B\"; return 0;", "SHP3004")]
    [InlineData("const string Value=\"A\"; return Read(in Value)?7:0;", "SHP3004")]
    [InlineData("const string Value=\"A\"; ref readonly string alias=ref Value; return 0;", "SHP3008")]
    public void Invalid_csharp_constant_expressions_and_writes_are_rejected(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidStringConstant", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("const string Value=null; return 0;", "SHP1004")]
    [InlineData("const string Value=default; return 0;", "SHP1004")]
    [InlineData("const string Value=default(string); return 0;", "SHP1004")]
    [InlineData("const string Value=\"\\ud800\"; return 0;", "SHP3024")]
    [InlineData("const string Value=\"\\ud83d\"+\"\\ude00\"; return 0;", "SHP3024")]
    [InlineData("const string Value=\"A\"; string moved=Value,other=moved; return moved==\"A\"?7:0;", "OWN2001")]
    [InlineData("const string Value=\"A\"; string text=Value; var bytes=text.AsBytes(); text+=\"B\"; return bytes[0];", "OWN2002")]
    public void Utf8_non_null_and_ordinary_owner_boundaries_remain_explicit(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Unused_members_cycles_access_and_templates_are_checked()
    {
        foreach (var (declaration, body, code) in new[] {
            ("class Text{public const string A=B,B=A;}", "return 0;", "SHP3053"),
            ("class Text{const string Value=\"A\";}", "return Text.Value==\"A\"?7:0;", "SHP1006"),
            ("class Text<T>{public const string Value=$\"{7}\";}", "return 0;", "SHP1004") })
            Assert.Contains(FrontendTests.Compile(Source(body, declaration)).Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Constants_add_no_declaration_storage_and_equal_text_uses_one_readonly_global()
    {
        const string source = "struct Empty{public const string Text=\"A中\";} static class Program{static int Main(){"+
            "const string Text=\"A中\"; string a=Text,b=Text; return a==b?7:0;}}";
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Empty(compilation.Hir!.Types.Single(type => type.Name == "Empty").Fields);
        var main = compilation.Hir.Functions.Single(function => function.Symbol.Name == "Main");
        Assert.IsType<HirEmpty>(main.Body.Statements[0]);
        Assert.DoesNotContain(compilation.Lir!.Functions.SelectMany(function => function.Slots), slot => slot.Name == "Text");
        var ir = compilation.EmitLlvm();
        Assert.Single(ir.Split('\n'), line => line.StartsWith("@sharpest_text", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("const string Text=\"A\"; return Text.AsBytes();")]
    [InlineData("return Words.Prefix.AsBytes();")]
    public void Constant_reads_keep_existing_temporary_view_lifetime_rules(string body)
    {
        var compilation = FrontendTests.Compile(Source("return 0;", members: "static ReadOnlySpan<byte> Bad(){"+body+"}"));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP3010");
    }

    [Fact]
    public void Qualified_constants_offer_existing_string_members()
    {
        var compilation = FrontendTests.Compile(Source("return Words.Wide.ByteLength==3&&Words.Wide.RuneCount==1&&Words.Prefix.AsBytes()[0]==65?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_constants_preserve_all_utf8_bytes(bool optimize)
    {
        var cases = Texts().ToArray();
        var constants = string.Join("", cases.Select((row, index) => "const string Text"+index+"="+row[1]+";"));
        var branches = string.Join("", cases.Select((_, index) => "if(kind=="+index+")return Text"+index+";"));
        var source = Words+" public static class Kernels{"+constants+"static string Get(int kind){"+branches+"return \"\";} "+
            "public static int Read(int kind,int index){string text=Get(kind); var bytes=text.AsBytes(); return index<0?bytes.Length:index<bytes.Length?bytes[index]:-1;}}";
        var compilation = Compilation.CreateLibrary(new SourceFile("string-constants.sp", source));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildLibraryAsync(compilation, Path.Combine(directory.Path, "constants.dll"), [new("read", "Kernels.Read")], optimize);
        var module = NativeLibrary.Load(build.LibraryPath);
        try
        {
            var read = Marshal.GetDelegateForFunctionPointer<ReadByte>(NativeLibrary.GetExport(module, "read"));
            for (int kind = 0; kind < cases.Length; kind++)
            {
                var expected = Encoding.UTF8.GetBytes((string)cases[kind][2]);
                Assert.Equal(expected.Length, read(kind, -1));
                for (int index = 0; index < expected.Length; index++) Assert.Equal(expected[index], read(kind, index));
                Assert.Equal(-1, read(kind, expected.Length));
            }
        }
        finally { NativeLibrary.Free(module); }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ReadByte(int kind, int index);
}
