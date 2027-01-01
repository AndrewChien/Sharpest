using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UsingStaticTests
{
    private const string Helpers = "namespace Helpers{public static class Numbers{public const int Seven=7;public static int Value=>7;public static int Read()=>7;public static T Keep<T>(T x)=>x;public enum Kind{Seven=7}public delegate int Reader();}public static class Extensions{public static int Plus(this int x,int y)=>x+y;}}";
    private static string ProgramSource(string body, string members = "") => "static class Program{static int Main(){" + body + "}" + members + "}";
    private static object[] Case(string name, string definitions, string program, int allocations = 0) => [name, definitions, program, allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("method", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Read();"));
        yield return Case("absolute", Helpers, "using static global::Helpers.Numbers;" + ProgramSource("return Read();"));
        yield return Case("global", "global using static Helpers.Numbers;" + Helpers, ProgramSource("return Read();"));
        yield return Case("constant", Helpers, "using static Helpers.Numbers;" + ProgramSource("const int x=Seven;return x;"));
        yield return Case("property", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Value;"));
        yield return Case("generic", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Keep(Read());"));
        yield return Case("explicit_generic", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Keep<int>(Seven);"));
        yield return Case("generic_body", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Run<int>();", "static int Run<T>()=>Keep(Read());"));
        yield return Case("constructed_generic", "public struct Box<T>{public static T Keep(T x)=>x;}", "using static Box<int>;" + ProgramSource("return Keep(7);"));
        yield return Case("constructed_generic_property", "public struct Box<T>{public static int Value=>7;}", "global using static Box<int>;" + ProgramSource("return Value;"));
        yield return Case("nested_enum", Helpers, "using static Helpers.Numbers;" + ProgramSource("Kind value=Kind.Seven;return (int)value;"));
        yield return Case("enum_member", Helpers, "using static Helpers.Numbers.Kind;" + ProgramSource("return (int)Seven;"));
        yield return Case("enum_initializer", Helpers, "using static Helpers.Numbers.Kind;enum Local{Value=(int)Seven}" + ProgramSource("return (int)Local.Value;"));
        yield return Case("nested_delegate", Helpers, "using static Helpers.Numbers;" + ProgramSource("Reader read=Read;return read();"));
        yield return Case("nested_generic_delegate", "public class Outer{public delegate T Reader<T>();}", "using static Outer;" + ProgramSource("Reader<int> read=static()=>7;return read();"));
        yield return Case("method_group", Helpers, "using static Helpers.Numbers;" + ProgramSource("System.Func<int> read=Read;return read();"));
        yield return Case("natural_method_group", Helpers, "using static Helpers.Numbers;" + ProgramSource("var read=Read;return read();"));
        yield return Case("generic_method_group", Helpers, "using static Helpers.Numbers;" + ProgramSource("System.Func<int,int> read=Keep;return read(7);"));
        yield return Case("natural_generic_group", Helpers, "using static Helpers.Numbers;" + ProgramSource("var read=Keep<int>;return read(7);"));
        yield return Case("output_inference", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Apply(Read);", "static T Apply<T>(System.Func<T> f)=>f();"));
        yield return Case("extension", Helpers, "using static Helpers.Extensions;" + ProgramSource("return 3.Plus(4);"));
        yield return Case("global_extension", "global using static Helpers.Extensions;" + Helpers, ProgramSource("return 3.Plus(4);"));
        yield return Case("duplicate", Helpers, "using static Helpers.Numbers;using static Helpers.Numbers;" + ProgramSource("return Read()+Seven-Value;"));
        yield return Case("outer_alias_target", Helpers, "using H=Helpers;namespace App{using static H.Numbers;" + ProgramSource("return Read();") + "}");
        yield return Case("outer_type_alias_target", Helpers, "using H=Helpers.Numbers;namespace App{using static H;" + ProgramSource("return Read();") + "}");
        yield return Case("outer_static_target", Helpers, "using static Helpers.Numbers;namespace App{using static Kind;" + ProgramSource("return (int)Seven;") + "}");
        yield return Case("outer_static_alias", Helpers, "using static Helpers.Numbers;namespace App{using K=Kind;" + ProgramSource("return (int)K.Seven;") + "}");
        yield return Case("lexical_scope", Helpers, "namespace App{using static Helpers.Numbers;namespace Inner{" + ProgramSource("return Read();") + "}}");
        yield return Case("nameof", Helpers, "using static Helpers.Numbers;" + ProgramSource("return nameof(Read)==\"Read\"&&nameof(Seven)==\"Seven\"&&nameof(Value)==\"Value\"&&nameof(Kind)==\"Kind\"?7:0;"));
        yield return Case("nameof_enum", Helpers, "using static Helpers.Numbers.Kind;" + ProgramSource("return nameof(Seven)==\"Seven\"?7:0;"));
        yield return Case("member_constant_initializer", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Local;", "const int Local=Seven;"));
        yield return Case("optional_parameter", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Run();", "static int Run(int x=Seven)=>x;"));
        yield return Case("containing_member", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Read();", "static int Read()=>7;"));
        yield return Case("containing_constant", Helpers, "using static Helpers.Numbers.Kind;" + ProgramSource("return Seven;", "const int Seven=7;"));
        yield return Case("local_value", Helpers, "using static Helpers.Numbers;" + ProgramSource("int Value=7;return Value;"));
        yield return Case("local_function", Helpers, "using static Helpers.Numbers;" + ProgramSource("return Read();int Read()=>7;"));
        var overloads = "public class A{public static int Read(int x)=>x;public static T Keep<T>(T x)=>x;}public class B{public static int Read(bool x)=>99;public static int Keep(int x)=>x;}";
        yield return Case("combined_overloads", overloads, "using static A;using static B;" + ProgramSource("return Read(7);"));
        yield return Case("combined_generic", overloads, "using static A;using static B;" + ProgramSource("return Keep(7);"));
        yield return Case("combined_method_group", overloads, "using static A;using static B;" + ProgramSource("System.Func<int,int> read=Read;return read(7);"));
        yield return Case("combined_group_argument", overloads, "using static A;using static B;" + ProgramSource("return Apply(Read);", "static int Apply(System.Func<int,int> f)=>f(7);"));
        yield return Case("combined_frozen_generic", overloads, "using static A;using static B;" + ProgramSource("return Run(7);", "static int Run<T>(T x)=>Keep(7);"));
        yield return Case("method_and_property", "public class A{public static int Read()=>7;}public class B{public static int Read=>99;}", "using static A;using static B;" + ProgramSource("return Read();"));
        yield return Case("method_group_over_property", "public class A{public static int Read()=>7;}public class B{public static int Read=>99;}", "using static A;using static B;" + ProgramSource("var read=Read;return read();"));
        yield return Case("delegate_property", "public class A{public static System.Func<int> Read=>static()=>7;}", "using static A;" + ProgramSource("return Read();"));
        yield return Case("property_receiver", "public struct Item{public int Value;}public class A{public static Item Current=>new(){Value=7};}", "using static A;" + ProgramSource("return Current.Value;"));
        yield return Case("owned_property", "public class Item{public int Value;}public class A{public static Item Create=>new(){Value=7};}", "using static A;" + ProgramSource("Item value=Create;return value.Value;"), 1);
        yield return Case("inner_precedence", "public class A{public static int Read()=>99;}public class B{public static int Read()=>7;}", "using static A;namespace App{using static B;" + ProgramSource("return Read();") + "}");
        yield return Case("inner_noninvocable", "public class A{public static int Read()=>7;}public class B{public const int Read=99;}", "using static A;namespace App{using static B;" + ProgramSource("return Read();") + "}");
        yield return Case("combined_group_frozen_generic", overloads, "using static A;using static B;" + ProgramSource("return Run<int>();", "static int Run<T>(){System.Func<int,int> read=Read;return read(7);}"));
        yield return Case("separate_lexical_groups", "public class A{public static int Read(int x)=>x;}public class B{public static int Read(bool x)=>99;}public class C{public static int Read(int x,int y)=>x+y;}", "namespace One{using static A;using static B;public class Runner{public static int Run()=>Read(7);}}namespace Two{using static A;using static C;" + ProgramSource("return One.Runner.Run()+Read(3,4)-Read(7);") + "}");
        yield return Case("specific_extension_host", "namespace Helpers{public static class A{public static int Read(this int x)=>7;}public static class B{public static int Read(this int x)=>99;}}", "using static Helpers.A;" + ProgramSource("return 0.Read();"));
        yield return Case("mixed_extension_imports", "namespace Helpers{public static class A{public static int Read(this int x,int y)=>x+y;}}namespace More{public static class B{public static int Read(this int x,bool y)=>99;}}", "using Helpers;using static More.B;" + ProgramSource("return 3.Read(4);"));
        yield return Case("nameof_owned_property", "public class Item{public int Value;}public class A{public static Item Create=>new(){Value=7};}", "using static A;" + ProgramSource("return nameof(Create)==\"Create\"?7:0;"));
        yield return Case("nameof_shadowed_operator", "public class A{public static int nameof(int x)=>x;}", "using static A;" + ProgramSource("return nameof(7);"));
    }

    [Theory] [MemberData(nameof(Values))]
    public void Static_imports_match_csharp_in_both_source_orders(string name, string definitions, string program, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(program, definitions));
        SourceFile[] sources = [new("definitions.sp", definitions), new("program.sp", program)];
        foreach (var order in new[] { sources, sources.Reverse().ToArray() })
        {
            var compilation = Compilation.Create(order);
            Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(allocations, result.AllocationCount);
            Assert.Equal(allocations, result.DropCount);
            compilation.EmitLlvm();
        }
    }

    [Theory]
    [InlineData("using static Missing;")]
    [InlineData("using static Helpers;")]
    [InlineData("using H=Helpers.Numbers;using static H;")]
    [InlineData("using Helpers;using static Numbers;")]
    [InlineData("using static Helpers.Numbers;using static Kind;")]
    [InlineData("global using H=Helpers.Numbers;using static H;")]
    [InlineData("using static Box<>;public struct Box<T>{}")]
    [InlineData("using static Broken<int>;public struct Broken<T>{public Missing Field;}")]
    [InlineData("using static Helpers.Numbers;global using static Helpers.Numbers;")]
    [InlineData("namespace Bad{global using static Helpers.Numbers;}")]
    public void Invalid_targets_and_positions_are_rejected_even_when_unused(string declarations) =>
        AssertRejectedByBoth(declarations + Helpers + ProgramSource("return 7;"));

    [Theory]
    [InlineData("using static Helpers.Extensions;", "return Plus(3,4);", "")]
    [InlineData("using static Helpers.Extensions;", "return nameof(Plus)==\"Plus\"?7:0;", "")]
    [InlineData("using static Helpers.Numbers;", "return Read(7);", "static int Read(bool x)=>7;")]
    [InlineData("using static Helpers.Numbers;", "int Read=7;return Read();", "")]
    [InlineData("using static Helpers.Numbers;using static Other;class Other{public const int Seven=7;}", "return Seven;", "")]
    [InlineData("using static Helpers.Numbers;using static Other;class Other{public static int Value=>7;}", "return Value;", "")]
    [InlineData("using static Helpers.Numbers;using static Other;class Other{public static int Read()=>7;}", "return Read();", "")]
    [InlineData("using static Helpers.Numbers;using static Other;class Other{public enum Kind{Seven=7}}", "Kind value=default;return (int)value;", "")]
    [InlineData("using static Hidden;class Hidden{private static int Read()=>7;}", "return Read();", "")]
    [InlineData("using static Hidden;class Hidden{public int Read()=>7;}", "return Read();", "")]
    [InlineData("using static Hidden;class Hidden{private enum Kind{Seven=7}}", "Kind value=default;return (int)value;", "")]
    [InlineData("using static Hidden;class Hidden{private delegate int Reader();}", "Reader read=static()=>7;return read();", "")]
    [InlineData("using static Helpers.Numbers;using static Other;class Other{public static int Read(int x)=>x;}", "return Read(7);", "static int Read(bool x)=>7;")]
    [InlineData("using static Helpers.Numbers;using static Other;class Other{public const int Seven=7;}", "return Local;", "const int Local=Seven;")]
    [InlineData("using static A;using static B;class A{public static int Read(int x)=>x;}class B{public static int Read(int x)=>x;}", "return Read(7);", "")]
    [InlineData("using static A;using static B;class A{public static int Read()=>7;}class B{public static int Read()=>7;}", "var read=Read;return read();", "")]
    [InlineData("using static A;class A{public static int Read(bool x)=>7;public static int Read(this int x)=>x;}", "return Read(7);", "")]
    [InlineData("using static A;class A{public enum E{Seven=7}}namespace App{class E{}}", "return (int)Seven;", "")]
    [InlineData("using static Helpers.Numbers;", "return Seven;int Seven()=>7;", "")]
    [InlineData("using static I;interface I{static abstract int Read();}", "return Read();", "")]
    [InlineData("using static I;interface I{public static abstract int Read();}", "System.Func<int> read=Read;return read();", "")]
    [InlineData("using static I;interface I{static abstract int Read();}", "var read=Read;return read();", "")]
    [InlineData("using static I;interface I{static abstract int Value{get;}}", "return Value;", "")]
    public void Invalid_uses_are_rejected(string declarations, string body, string members) =>
        AssertRejectedByBoth(declarations + Helpers + ProgramSource(body, members));

    private static void AssertRejectedByBoth(string source)
    {
        var reference = CSharpCompilation.Create("InvalidStaticImport", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var compilation = Compilation.Create(new SourceFile("imports.sp", source));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Ordinary_imports_do_not_leak_between_files_namespace_declarations_or_compilations()
    {
        var program = ProgramSource("return Read();");
        Assert.False(Compilation.Create(new SourceFile("imports.sp", "using static Helpers.Numbers;" + Helpers), new SourceFile("program.sp", program)).Success);
        Assert.False(Compilation.Create(new SourceFile("program.sp", Helpers + "namespace App{using static Helpers.Numbers;}namespace App{" + program + "}")).Success);
        Assert.True(Compilation.Create(new SourceFile("imports.sp", "global using static Helpers.Numbers;" + Helpers), new SourceFile("program.sp", program)).Success);
        Assert.False(Compilation.Create(new SourceFile("imports.sp", Helpers), new SourceFile("program.sp", program)).Success);
    }

    [Theory]
    [InlineData("Item x=Create;Item y=x;return x.Value;", "OWN2001")]
    [InlineData("Item x;return x.Value;", "SHP2001")]
    public void Static_imports_keep_ownership_and_initialization_checks(string body, string code)
    {
        var source = "using static Factory;class Item{public int Value;}class Factory{public static Item Create=>new(){Value=7};}" + ProgramSource(body);
        var compilation = Compilation.Create(new SourceFile("imports.sp", source));
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
