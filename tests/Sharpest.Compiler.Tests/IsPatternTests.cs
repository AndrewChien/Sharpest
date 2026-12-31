using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class IsPatternTests
{
    private static string Source(string body, string helpers = "") => """
        using System;
        enum Code:byte{None=0,A=1,Alias=1,B=2}
        class Leaf{public int Value;}
        struct Owner{public string Text;}
        static class Words{public const string A="A";public const int Seven=7;}
        static class Secret{private const int Seven=7;private enum Hidden{A}}
        static class Program{
            static string Dynamic(){string text="";text+="A";return text;}
            static string NextText(ref int calls){calls++;return Dynamic();}
            static int Next(ref int calls){calls++;return calls;}
            static int Output(out int value){value=7;return 7;}
            static string Take(string text)=>text;
            static ref readonly string Select(in string text)=>ref text;
            static T Pick<T>(in string text,T value)=>text is "A"?value:value;
        """ + helpers + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["constant", "int value=7;return value is 7?7:0;", 7, 0];
        yield return ["false_constant", "int value=8;return value is 7?0:7;", 7, 0];
        yield return ["named_constants", "const int Seven=7;int value=7;return value is Seven && value is Words.Seven?7:0;", 7, 0];
        yield return ["global_names", "int value=7;string text=\"A\";return value is global::Words.Seven && text is global::Words.A?7:0;", 7, 0];
        yield return ["name_hides_type", "const int Code=7;int value=7;return value is Code?7:0;", 0, 0];
        yield return ["different_types", "int value=7;string text=Dynamic();return !(value is byte) && !(text is int) && text==\"A\"?7:0;", 7, 1];
        yield return ["integer_range", "int value=-7;return value is >=-10 and <0 && value is not(0 or 1)?7:0;", 7, 0];
        yield return ["integer_ends", "int low=int.MinValue,high=int.MaxValue;return low is <=int.MinValue && high is >=int.MaxValue && low is not int.MaxValue?7:0;", 7, 0];
        yield return ["byte_domain", "int count=0;for(int i=0;i<256;i++){byte value=(byte)i;if(value is 0 or 255)count++;}return count;", 2, 0];
        yield return ["chars", "char value='中';return value is >='一' and <='龥' && '\\ud800' is '\\ud800'?7:0;", 7, 0];
        yield return ["bools", "bool value=false;return value is false && true is not false?7:0;", 7, 0];
        yield return ["enums", "Code value=Code.A;return value is Code.Alias && (Code)3 is not(Code.A or Code.B) && Code.None is 0?7:0;", 7, 0];
        yield return ["scalar_type", "int value=7;byte small=2;Code code=Code.A;return value is int && small is byte && code is Code?7:0;", 7, 0];
        yield return ["discard", "int value=7;return value is var _ && value is int _ && value is (int)?7:0;", 7, 0];
        yield return ["single_scalar_evaluation", "int calls=0;bool found=Next(ref calls) is >0 and <3;return found && calls==1?7:0;", 7, 0];
        yield return ["input_assignment", "int calls=0,value=0;bool found=(value=Next(ref calls)) is 1;return found && value==1 && calls==1?7:0;", 7, 0];
        yield return ["short_circuit", "int calls=0;bool first=false && Next(ref calls) is 1;bool second=true || Next(ref calls) is 2;return !first && second && calls==0?7:0;", 7, 0];
        yield return ["while_condition", "int value=0;while(value++ is <3){}return value;", 4, 0];
        yield return ["output_local", "return Output(out var value) is 7 && value==7?7:0;", 7, 0];
        yield return ["string_constants", "const string A=\"A\";string text=\"A\";return text is A && text is Words.A && text is (\"\"+Words.A)?7:0;", 7, 0];
        yield return ["string_logical", "string text=\"A\";return text is not(\"B\" or \"中\") and (Words.A or \"C\")?7:0;", 7, 0];
        yield return ["text_bytes", "return \"\" is \"\" && \"A\\0B\" is \"A\\0B\" && \"中😀\" is \"中😀\" && \"e\\u0301\" is not \"é\"?7:0;", 7, 0];
        yield return ["string_unmatched", "string text=\"C\";return text is \"A\" or \"B\"?0:7;", 7, 0];
        yield return ["borrow_then_move", "string text=Dynamic();bool found=text is Words.A;string moved=Take(text);return found && moved==\"A\"?7:0;", 7, 1];
        yield return ["borrow_then_mutate", "string text=Dynamic();bool found=text is \"A\";text+=\"B\";return found && text==\"AB\"?7:0;", 7, 1];
        yield return ["single_string_evaluation", "int calls=0;bool found=NextText(ref calls) is \"A\" or \"B\";return found && calls==1?7:0;", 7, 1];
        yield return ["string_type", "int calls=0;bool found=NextText(ref calls) is string;return found && calls==1?7:0;", 7, 1];
        yield return ["string_discard", "string text=Dynamic();return text is var _ && text is string _ && text is (string) && text==\"A\"?7:0;", 7, 1];
        yield return ["field", "Owner owner=new(){Text=Dynamic()};return owner.Text is \"A\" && owner.Text==\"A\"?7:0;", 7, 1];
        yield return ["array", "string[] values={Dynamic()};int index=0;bool found=values[index++] is \"A\";return found && index==1 && values[0]==\"A\"?7:0;", 7, 2];
        yield return ["borrow_return", "string text=Dynamic();return Select(in text) is \"A\" && text==\"A\"?7:0;", 7, 1];
        yield return ["generic_owner", "string text=Dynamic();Leaf value=Pick(in text,new Leaf{Value=7});return text is \"A\"?value.Value:0;", 7, 2];
        yield return ["nullable_unchanged", "int? empty=null,value=7;return empty is null && value is not null && value is {}?7:0;", 7, 0];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_evaluation_and_resources_match_csharp(string name, string body, int expected, int allocations)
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
    [InlineData("int value=7;return value is true?1:0;", "SHP3020")]
    [InlineData("int value=7;return value is null?1:0;", "SHP3020")]
    [InlineData("int value=7,other=7;return value is other?1:0;", "SHP3020")]
    [InlineData("byte value=7;return value is 256?1:0;", "SHP3020")]
    [InlineData("bool value=true;return value is >false?1:0;", "SHP3020")]
    [InlineData("string text=\"A\";return text is 7?1:0;", "SHP3020")]
    [InlineData("string text=\"A\";return text is <\"B\"?1:0;", "SHP3020")]
    [InlineData("int value=7;return value is 1 and 2?1:0;", "SHP3022")]
    public void Invalid_csharp_patterns_are_rejected(string body, string code)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidIsPattern", [CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        AssertRejected(source, code);
    }

    [Theory]
    [InlineData("int value=7;return value is int captured?captured:0;", "SHP3020")]
    [InlineData("int value=7;return value is var captured?captured:0;", "SHP3020")]
    [InlineData("string text=\"A\";return text is string captured?7:0;", "SHP3020")]
    [InlineData("string text=\"A\";return text is null?1:0;", "SHP3020")]
    [InlineData("Code value=Code.A;return value is >Code.None?1:0;", "SHP3020")]
    [InlineData("string text=\"A\";return text is \"\\ud800\"?1:0;", "SHP3024")]
    [InlineData("Leaf value=new();return value is Leaf?1:0;", "SHP3020")]
    [InlineData("int? value=7;return value is >0?1:0;", "SHP3029")]
    [InlineData("int value;return value is 7?1:0;", "SHP2001")]
    [InlineData("string text;return text is var _?1:0;", "SHP2001")]
    [InlineData("string text=Dynamic();string moved=text;return text is string?1:0;", "OWN2001")]
    [InlineData("string text=Dynamic();ref string alias=ref text;bool found=text is \"A\";return found && alias==\"A\"?7:0;", "OWN2002")]
    [InlineData("return Select(Dynamic()) is \"A\"?7:0;", "SHP3010")]
    public void Unsupported_captures_and_unsafe_uses_are_rejected(string body, string code) => AssertRejected(Source(body), code);

    private static void AssertRejected(string source, string code)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Fact]
    public void Text_temporary_is_released_at_the_enclosing_full_expression()
    {
        var compilation = FrontendTests.Compile(Source("bool found=Dynamic() is \"A\";Leaf value=new(){Value=7};return found?value.Value:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(["allocate:string#1", "drop:string#1", "allocate:Leaf#2", "drop:Leaf#2"], compilation.InterpretWithResources().Events);
    }

    [Fact]
    public void Named_patterns_keep_imports_generic_owners_and_access_checks()
    {
        const string source = """
            using Names;
            namespace Names { public static class Words<T> { public const int Seven=7; public const string A="A"; } }
            static class Program {
                static int Main()=>7 is Words<int>.Seven && "A" is Words<byte>.A &&
                    7 is Names.Words<int>.Seven && "A" is Names.Words<byte>.A?7:0;
            }
            """;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var qualified = source.Replace("using Names;", "").Replace("is Words<", "is Names.Words<");
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(qualified));
        var withoutImports = FrontendTests.Compile(qualified);
        Assert.True(withoutImports.Success, string.Join("\n", withoutImports.Diagnostics));
        Assert.Equal(7, withoutImports.Interpret());
        AssertRejected(Source("return 7 is Secret.Seven?7:0;"), "SHP1006");
        AssertRejected(Source("return 7 is Secret.Hidden?7:0;"), "SHP1006");
        AssertRejected(Source("Owner Words=new(){Text=\"A\"};return \"A\" is Words.A?7:0;"), "SHP3020");
    }

    public static IEnumerable<object[]> NativeValues() => Values()
        .Where(row => (string)row[0] is "byte_domain" or "single_string_evaluation" or "string_type" or "global_names" or "different_types")
        .SelectMany(row => new[] { row.Append(false).ToArray(), row.Append(true).ToArray() });

    [WindowsTheory]
    [MemberData(nameof(NativeValues))]
    public async Task Native_patterns_preserve_values(string name, string body, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(Source(body));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10))).ExitCode);
    }
}
