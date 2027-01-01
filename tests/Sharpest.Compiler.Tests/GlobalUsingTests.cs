using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class GlobalUsingTests
{
    private const string Item = "namespace Models{public struct Item{public int Value;}}";
    private static string ProgramSource(string body, string members = "") => "static class Program{static int Main(){" + body + "}" + members + "}";
    private static object[] Case(string name, string imports, string program, int allocations = 0) => [name, imports, program, allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("cross_file", "global using Models;" + Item, ProgramSource("Item item=new(){Value=7};return item.Value;"));
        yield return Case("absolute_import", "global using global::Models;" + Item, ProgramSource("Item item=new(){Value=7};return item.Value;"));
        yield return Case("absolute_type", "global using Other;namespace Other{struct Item{public int Value;}}" + Item, ProgramSource("global::Models.Item item=new(){Value=7};return item.Value;"));
        yield return Case("file_namespace", "global using Models;" + Item, "namespace App;" + ProgramSource("Item item=new(){Value=7};return item.Value;"));
        yield return Case("nested_namespace", "global using Models;" + Item, "namespace App.Inner{" + ProgramSource("Item item=new(){Value=7};return item.Value;") + "}");
        yield return Case("multiple", "global using Models;global using More;" + Item + "namespace More{public struct Other{public int Value;}}", ProgramSource("Item first=new(){Value=3};Other second=new(){Value=4};return first.Value+second.Value;"));
        yield return Case("duplicate", "global using Models;global using Models;" + Item, "using Models;" + ProgramSource("Item item=new(){Value=7};return item.Value;"));
        yield return Case("duplicate_across_files", "global using Models;" + Item, "global using Models;" + ProgramSource("Item item=new(){Value=7};return item.Value;"));
        yield return Case("unused_source_namespace", "global using Models;namespace Models{}", ProgramSource("return 7;"));
        yield return Case("generic", "global using Models;namespace Models{public struct Box<T>{public T Value;}}", ProgramSource("Box<int> item=new(){Value=7};return item.Value;"));
        yield return Case("generic_arguments", "global using Models;" + Item + "namespace Models{public struct Box<T>{public T Value;}}", ProgramSource("Box<Item> item=new(){Value=new(){Value=7}};return item.Value.Value;"));
        yield return Case("generic_body", "global using Models;namespace Models{public struct Box<T>{public T Value;}}", ProgramSource("return Forward(7);", "static T Forward<T>(T value){Box<T> box=new(){Value=value};return box.Value;}"));
        yield return Case("generic_owner", "global using Models;namespace Models{public struct Box<T>{public T Value;public readonly int Seven()=>7;}}", ProgramSource("return Read<int>();", "static int Read<T>()where T:unmanaged{Box<T> item=new(){Value=default};return item.Seven();}"));
        yield return Case("delegate", "global using Callbacks;namespace Callbacks{public delegate int Read();}", ProgramSource("Read read=static()=>7;return read();"));
        yield return Case("generic_delegate", "global using Callbacks;namespace Callbacks{public delegate T Keep<T>(T value);}", ProgramSource("Keep<int> read=static value=>value;return read(7);"));
        yield return Case("enum", "global using Colors;namespace Colors{public enum Shade{Seven=7}}", ProgramSource("Shade shade=Shade.Seven;return (int)shade;"));
        yield return Case("nested_enum", "global using Models;namespace Models{public struct Holder{public enum Kind{Seven=7}}}", ProgramSource("return (int)Holder.Kind.Seven;"));
        yield return Case("nested_delegate", "global using Models;namespace Models{public struct Holder{public delegate int Read();}}", ProgramSource("Holder.Read read=static()=>7;return read();"));
        yield return Case("record", "global using Models;namespace Models{public readonly record struct Item(int Value);}", ProgramSource("Item item=new(7);return item.Value;"));
        yield return Case("owned", "global using Models;namespace Models{public class Leaf{public int Value;}}", ProgramSource("Leaf item=Create();return item.Value;", "static Leaf Create()=>new(){Value=7};"), 1);
        yield return Case("constraint", "global using Models;namespace Models{public interface I{int Read();}public struct Item:I{public int Read()=>7;}}", ProgramSource("return Read(new Item());", "static int Read<T>(T item)where T:I=>item.Read();"));
        yield return Case("static_method", "global using Helpers;namespace Helpers{public static class Numbers{public static int Seven()=>7;}}", ProgramSource("return Numbers.Seven();"));
        yield return Case("method_group", "global using Helpers;namespace Helpers{public static class Numbers{public static int Seven()=>7;}}", "using System;" + ProgramSource("var read=Numbers.Seven;return read();"));
        yield return Case("constant", "global using Models;namespace Models{public struct Item{public const int Seven=7;}}", ProgramSource("return Item.Seven;"));
        yield return Case("nameof", "global using Models;" + Item, ProgramSource("return nameof(Item)==\"Item\"&&nameof(Item.Value)==\"Value\"?7:0;"));
        yield return Case("nameof_local_generic_argument", "global using System.Collections.Generic;", "namespace App{struct Local{}" + ProgramSource("return nameof(List<Local>)==\"List\"?7:0;") + "}");
        yield return Case("nameof_qualified_generic_argument", "global using System;", "namespace App{struct Local{}" + ProgramSource("return nameof(System.Collections.Generic.List<Local>)==\"List\"&&nameof(System.Func<Local>)==\"Func\"?7:0;") + "}");
        yield return Case("nameof_imported_generic_argument", "global using System.Collections.Generic;" + Item, "namespace App{using Models;" + ProgramSource("return nameof(List<Item>)==\"List\"?7:0;") + "}");
        yield return Case("extension", "global using Helpers;namespace Helpers{public static class Extensions{public static int Plus(this int value,int other)=>value+other;}}", ProgramSource("return 3.Plus(4);"));
        yield return Case("generic_extension", "global using Helpers;namespace Helpers{public static class Extensions{public static T Keep<T>(this T value)=>value;}}", ProgramSource("return 7.Keep();"));
        yield return Case("namespace_extension_precedence", "global using Helpers;namespace Helpers{public static class Extensions{public static int Read(this int value)=>99;}}", "namespace App{static class Extensions{public static int Read(this int value)=>7;}" + ProgramSource("return 0.Read();") + "}");
        yield return Case("local_extension_precedence", "global using A;namespace A{public static class Extensions{public static int Read(this int value)=>99;}}namespace B{public static class Extensions{public static int Read(this int value)=>7;}}", "namespace App{using B;" + ProgramSource("return 0.Read();") + "}");
        yield return Case("direct_type_precedence", "global using Models;namespace Models{public struct Item{public int Read()=>99;}}", "namespace App{struct Item{public int Read()=>7;}" + ProgramSource("Item item=new();return item.Read();") + "}");
        yield return Case("inner_import_precedence", "global using A;namespace A{public struct Item{public int Read()=>99;}}namespace B{public struct Item{public int Read()=>7;}}", "namespace App{using B;" + ProgramSource("Item item=new();return item.Read();") + "}");
        yield return Case("inner_import_beats_root_type", "global using Models;" + Item, "struct Item{public int Read()=>99;}namespace App{using Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}");
        yield return Case("parent_namespace_precedence", "global using Models;namespace Models{public struct Item{public int Read()=>99;}}namespace App{public struct Item{public int Read()=>7;}}", "namespace App.Inner{" + ProgramSource("Item item=new();return item.Read();") + "}");
        yield return Case("relative_namespace", "global using Other;namespace Other{}namespace Lib{public struct Item{public int Read()=>99;}}namespace App.Lib{public struct Item{public int Read()=>7;}}", "namespace App{using Lib;" + ProgramSource("Item item=new();return item.Read();") + "}");
        yield return Case("absolute_local_namespace", "global using Other;namespace Other{}namespace Lib{public struct Item{public int Read()=>7;}}namespace App.Lib{public struct Item{public int Read()=>99;}}", "namespace App{using global::Lib;" + ProgramSource("Item item=new();return item.Read();") + "}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Compilation_wide_imports_match_csharp_in_both_source_orders(string name, string imports, string program, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(program, imports));
        SourceFile[] sources = [new("imports.sp", imports), new("program.sp", program)];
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
    [InlineData("global using System;", "static class Program{static int Main()=>nameof(System.Other.List<int>)==\"List\"?7:0;}")]
    [InlineData("global using Missing;", "static class Program{static int Main()=>7;}")]
    [InlineData("global using Models.Item;namespace Models{public struct Item{}}", "static class Program{static int Main()=>7;}")]
    [InlineData("namespace Models{global using System;}", "static class Program{static int Main()=>7;}")]
    [InlineData("using System;global using Models;namespace Models{}", "static class Program{static int Main()=>7;}")]
    [InlineData("global using A;global using B;namespace A{public struct Item{}}namespace B{public struct Item{}}", "static class Program{static int Main(){Item value=new();return 7;}}")]
    [InlineData("global using A;namespace A{public struct Item{}}namespace B{public struct Item{}}", "using B;static class Program{static int Main(){Item value=new();return 7;}}")]
    [InlineData("global using A;namespace A.B{public struct Item{}}", "static class Program{static int Main(){B.Item value=new();return 7;}}")]
    [InlineData("global using A;global using B;namespace A.B{public struct Item{}}", "static class Program{static int Main()=>7;}")]
    [InlineData("using Models;namespace Models{public struct Item{}}", "static class Program{static int Main(){Item value=new();return 7;}}")]
    [InlineData("namespace Models{using Other;}namespace Other{public struct Item{}}", "static class Program{static int Main(){Item value=new();return 7;}}")]
    [InlineData("global using A;global using B;namespace A{public static class E{public static int Read(this int x)=>7;}}namespace B{public static class E{public static int Read(this int x)=>7;}}", "static class Program{static int Main()=>0.Read();}")]
    public void Invalid_directives_ambiguous_names_and_import_leaks_match_csharp_rejections(string imports, string program)
    {
        var reference = CSharpCompilation.Create("InvalidGlobalUsing",
            [CSharpSyntaxTree.ParseText(imports, new CSharpParseOptions(LanguageVersion.CSharp12)), CSharpSyntaxTree.ParseText(program, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = Compilation.Create(new SourceFile("imports.sp", imports), new SourceFile("program.sp", program));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("global using Missing;", "SHP1002")]
    [InlineData("global using Models.Item;namespace Models{public struct Item{}}", "SHP1004")]
    [InlineData("namespace Models{global using System;}", "SHP1004")]
    [InlineData("using System;global using Models;namespace Models{}", "SHP1004")]
    [InlineData("global using unsafe Alias=int*;", "SHP0002")]
    [InlineData("global using static System.Math;", "SHP0002")]
    public void Directive_diagnostics_keep_the_source_path(string imports, string code)
    {
        var compilation = Compilation.Create(new SourceFile("imports.sp", imports), new SourceFile("program.sp", ProgramSource("return 7;")));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Location.Path == "imports.sp");
    }

    [Fact]
    public void Global_imports_do_not_leak_between_compilations()
    {
        var program = ProgramSource("Item value=new(){Value=7};return value.Value;");
        var imported = Compilation.Create(new SourceFile("imports.sp", "global using Models;" + Item), new SourceFile("program.sp", program));
        Assert.True(imported.Success, string.Join("\n", imported.Diagnostics));
        var separate = Compilation.Create(new SourceFile("models.sp", Item), new SourceFile("program.sp", program));
        Assert.False(separate.Success);
    }

    [Fact]
    public void Compiler_attributes_and_borrow_contracts_use_global_imports()
    {
        const string imports = "global using Sharpest.CompilerServices;global using System.Runtime.CompilerServices;";
        var program = ProgramSource("Item item=new();int value=7;return Read(in item,in value);",
            "[MethodImpl(MethodImplOptions.NoInlining)]static ref readonly int Read<T>(in T item,in int value)where T:I=>ref item.Read(in value);") +
            "interface I{[ReadOnlyReceiver][return:BorrowedFrom(\"value\")]ref readonly int Read(in int value);}readonly struct Item:I{public ref readonly int Read(in int other)=>ref other;}";
        const string attributes = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(program, imports + attributes));
        var compilation = Compilation.Create(new SourceFile("imports.sp", imports), new SourceFile("program.sp", program));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Contains(compilation.Hir!.Functions, function => function.Symbol.NoInlining);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("Leaf value=new(){Value=7};Leaf moved=value;return value.Value;", "OWN2001")]
    [InlineData("Leaf value;return value.Value;", "SHP2001")]
    [InlineData("return Leaf.Secret;", "SHP1006")]
    public void Imports_do_not_relax_ownership_initialization_or_access(string body, string code)
    {
        var compilation = Compilation.Create(new SourceFile("imports.sp", "global using Models;namespace Models{public class Leaf{public int Value;private const int Secret=7;}}"),
            new SourceFile("program.sp", ProgramSource(body)));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
