using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NamespaceImportTests
{
    private const string Models = "namespace Models{public struct Item{public int Value;}}namespace Models.Inner{public struct Nested{public int Value;}}";
    private static string ProgramSource(string body) => "static class Program{static int Main(){" + body + "}}";
    private static object[] Case(string name, string definitions, string program) => [name, definitions, program];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("ordinary", Models, "using Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("absolute", Models, "using global::Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("child_namespace_target", Models, "using Models.Inner;" + ProgramSource("Nested value=new(){Value=7};return value.Value;"));
        yield return Case("duplicate", Models, "using Models;using Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("global_and_ordinary", "global using Models;" + Models, "using Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("empty_namespace", "namespace Empty{}", "using Empty;" + ProgramSource("return 7;"));
        yield return Case("parent_namespace", "namespace Parent.Child{}", "using Parent;" + ProgramSource("return 7;"));
        yield return Case("relative_namespace", "namespace App.Models{public struct Item{public int Value;}}", "namespace App{using Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}");
        yield return Case("relative_namespace_precedence", Models + "namespace App.Models{public struct Item{public bool Value;}}", "namespace App{using Models;" + ProgramSource("Item value=new(){Value=true};return value.Value?7:0;") + "}");
        yield return Case("absolute_namespace_precedence", Models + "namespace App.Models{public struct Item{public bool Value;}}", "namespace App{using global::Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}");
        yield return Case("outer_alias", Models, "using M=Models;namespace App{using M;" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}");
        yield return Case("outer_alias_child", Models, "using M=Models;namespace App{using M.Inner;" + ProgramSource("Nested value=new(){Value=7};return value.Value;") + "}");
        yield return Case("outer_alias_qualified", Models, "using M=Models;namespace App{using M::Inner;" + ProgramSource("Nested value=new(){Value=7};return value.Value;") + "}");
        yield return Case("global_alias_in_inner_target", "global using M=Models;" + Models, "namespace App{using M;" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}");
        yield return Case("file_namespace", Models, "namespace App;using Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("dotted_namespace", Models, "namespace App.Inner{using Models;" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}");
        yield return Case("escaped_target", Models, "using @Models.@Inner;" + ProgramSource("Nested value=new(){Value=7};return value.Value;"));
        yield return Case("escaped_declaration", "namespace @Models.@Inner{public struct Item{public int Value;}}", "using Models.Inner;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("unicode_escape", Models, "using Mod\\u0065ls;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("keyword_namespace", "namespace @class{public struct Item{public int Value;}}", "using @class;" + ProgramSource("Item value=new(){Value=7};return value.Value;"));
        yield return Case("escaped_global", "global using @Models.@Inner;" + Models, ProgramSource("Nested value=new(){Value=7};return value.Value;"));
        yield return Case("escaped_outer_namespace", Models, "namespace @App{using @Models;namespace @Inner{" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}}");
        yield return Case("declaration_environment", Models, "using M=Models;namespace App{using M;namespace Inner{using M=Other;" + ProgramSource("Item value=new(){Value=7};return value.Value;") + "}}namespace Other{public struct Item{public bool Value;}}");
        yield return Case("extension_namespace", "namespace @Helpers{public static class Extensions{public static int Seven(this int value)=>7;}}", "using Helpers;" + ProgramSource("return 0.Seven();"));
        yield return Case("builtin_namespace", "", "using @System;using System.Collections.Generic;" + ProgramSource("ReadOnlySpan<int> values=stackalloc int[]{7};return values[0];"));
    }

    [Theory] [MemberData(nameof(Values))]
    public void Valid_targets_match_csharp_in_both_source_orders(string name, string definitions, string program)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(program, definitions));
        SourceFile[] sources = [new("definitions.sp", definitions), new("program.sp", program)];
        foreach (var order in new[] { sources, sources.Reverse().ToArray() })
        {
            var compilation = Compilation.Create(order);
            Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
            var result = compilation.InterpretWithResources();
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(0, result.AllocationCount);
            Assert.Equal(0, result.DropCount);
            compilation.EmitLlvm();
        }
    }

    [Theory]
    [InlineData("using Missing;")]
    [InlineData("using Models.Item;")]
    [InlineData("using global::Models.Item;")]
    [InlineData("using Models.Missing;")]
    [InlineData("using Models;using Inner;")]
    [InlineData("using Models;namespace App{using Inner;}")]
    [InlineData("using M=Models;using M;")]
    [InlineData("using M=Models;using M::Inner;")]
    [InlineData("global using M=Models;using M;")]
    [InlineData("using T=Models.Item;namespace App{using T;}")]
    [InlineData("using M=Models;namespace App{using M.Item;}")]
    [InlineData("using Models.Box<int>;namespace Models{public struct Box<T>{}}")]
    [InlineData("using Models.Box<>;namespace Models{public struct Box<T>{}}")]
    [InlineData("namespace App{using Models;class Models{}}")]
    [InlineData("namespace App{using Models.Inner;class Models{}}")]
    [InlineData("global using Missing;")]
    [InlineData("using System;class System{}")]
    [InlineData("global using System;class System{}")]
    public void Invalid_targets_are_rejected_even_when_unused(string declarations)
    {
        var source = declarations + Models + ProgramSource("return 7;");
        var reference = CSharpCompilation.Create("InvalidNamespaceImport", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var compilation = Compilation.Create(new SourceFile("imports.sp", source));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Location.Path == "imports.sp");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("using Missing;", "SHP1002")]
    [InlineData("using Models.Item;", "SHP1004")]
    [InlineData("using Models.Box<int>;", "SHP1004")]
    public void Invalid_directive_diagnostics_point_to_the_directive_file(string directive, string code)
    {
        var compilation = Compilation.Create(new SourceFile("bad-import.sp", directive),
            new SourceFile("definitions.sp", Models + "namespace Models{public struct Box<T>{}}"), new SourceFile("program.sp", ProgramSource("return 7;")));
        Assert.Contains(compilation.Diagnostics, d => d.Code == code && d.Location.Path == "bad-import.sp" && d.Location.Line == 1);
    }

    [Theory]
    [InlineData("using Missing;")]
    [InlineData("global using Missing;")]
    public void Every_invalid_declaration_keeps_its_own_diagnostic(string directive)
    {
        var compilation = Compilation.Create(new SourceFile("first.sp", directive), new SourceFile("second.sp", directive),
            new SourceFile("program.sp", ProgramSource("return 7;")));
        foreach (var path in new[] { "first.sp", "second.sp" })
            Assert.Single(compilation.Diagnostics, d => d.Code == "SHP1002" && d.Location.Path == path);
    }

    [Fact]
    public void Namespace_targets_cannot_instantiate_generic_bodies()
    {
        var source = "using Models.Box<int>;namespace Models{public struct Box<T>{public Box<T[]> Value;}}" + ProgramSource("return 7;");
        var compilation = Compilation.Create(new SourceFile("imports.sp", source));
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1004");
        Assert.DoesNotContain(compilation.Diagnostics, d => d.Code == "SHP3039");
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }
}
