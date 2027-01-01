using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class UsingAliasTests
{
    private const string Models = "namespace Models{public struct Item{public int Value;public readonly int Read()=>Value;}public struct Box<T>{public T Value;}}";
    private static string ProgramSource(string body, string members = "") => "static class Program{static int Main(){" + body + "}" + members + "}";
    private static object[] Case(string name, string definitions, string program, int allocations = 0) => [name, definitions, program, allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("namespace", Models, "using M=Models;" + ProgramSource("M.Item x=new(){Value=7};return x.Value;"));
        yield return Case("namespace_colon", Models, "using M=Models;" + ProgramSource("M::Item x=new(){Value=7};return x.Value;"));
        yield return Case("global_namespace", "global using M=Models;" + Models, ProgramSource("M.Item x=new(){Value=7};return x.Value;"));
        yield return Case("global_type", "global using I=Models.Item;" + Models, ProgramSource("I x=new(){Value=7};return x.Read();"));
        yield return Case("global_generic_type", "global using I=Models.Box<int>;" + Models, ProgramSource("I x=new(){Value=7};return x.Value;"));
        yield return Case("absolute_target", Models, "using M=global::Models;" + ProgramSource("M::Item x=new(){Value=7};return x.Value;"));
        yield return Case("absolute_use", Models, "using M=Models;" + ProgramSource("global::Models.Item x=new(){Value=7};return x.Value;"));
        yield return Case("escaped", Models, "using @return=Models.Item;" + ProgramSource("@return x=new(){Value=7};return x.Value;"));
        yield return Case("global_identifier", Models, "using global=Models;" + ProgramSource("global.Item x=new(){Value=7};return x.Value;"));
        yield return Case("namespace_generic", Models, "using M=Models;" + ProgramSource("M.Box<int> x=new(){Value=7};return x.Value;"));
        yield return Case("namespace_colon_generic", Models, "using M=Models;" + ProgramSource("M::Box<int> x=new(){Value=7};return x.Value;"));
        yield return Case("generic_arguments", Models, "using I=Models.Item;using M=Models;" + ProgramSource("M.Box<I> x=new(){Value=new(){Value=7}};return x.Value.Value;"));
        yield return Case("number", "", "using Number=int;" + ProgramSource("Number x=7;return x;"));
        yield return Case("small_scalars", "", "using Byte=byte;using Character=char;using Flag=bool;" + ProgramSource("Byte x=3;Character y=(char)4;Flag ok=true;return ok?x+y:0;"));
        yield return Case("tuple", "", "using Pair=(int Left,int Right);" + ProgramSource("Pair pair=(3,4);return pair.Left+pair.Right;"));
        yield return Case("array", "", "using Numbers=int[];" + ProgramSource("Numbers values=new int[]{3,4};return values[0]+values[1];"), 1);
        yield return Case("list", "", "using Numbers=System.Collections.Generic.List<int>;" + ProgramSource("Numbers values=new(){3,4};return values[0]+values[1];"), 1);
        yield return Case("nullable", "", "using Maybe=int?;" + ProgramSource("Maybe x=7;return x.Value;"));
        yield return Case("readonly_view", "", "using View=System.ReadOnlySpan<int>;" + ProgramSource("View x=stackalloc int[]{3,4};return x[0]+x[1];"));
        yield return Case("empty_view", "", "using View=System.ReadOnlySpan<int>;" + ProgramSource("View x=View.Empty;return x.Length==0?7:0;"));
        yield return Case("builtin_namespace", "", "using S=System;using G=System.Collections.Generic;" + ProgramSource("G.List<int> x=new(){7};S.ReadOnlySpan<int> y=stackalloc int[]{7};return x[0]==y[0]?7:0;"), 1);
        yield return Case("builtin_colon", "", "using S=System;" + ProgramSource("S::ReadOnlySpan<int> x=stackalloc int[]{7};return x[0];"));
        yield return Case("delegate", "namespace Callbacks{public delegate int Read();}", "using F=Callbacks.Read;" + ProgramSource("F read=static()=>7;return read();"));
        yield return Case("generic_delegate", "namespace Callbacks{public delegate T Keep<T>(T value);}", "using F=Callbacks.Keep<int>;" + ProgramSource("F read=static value=>value;return read(7);"));
        yield return Case("builtin_delegate", "", "using F=System.Func<int,int>;" + ProgramSource("F read=static value=>value;return read(7);"));
        yield return Case("builtin_action", "", "using S=System;" + ProgramSource("S.Action run=static()=>{};run();return 7;"));
        yield return Case("enum", "namespace Colors{public enum Shade{Seven=7}}", "using E=Colors.Shade;" + ProgramSource("E value=E.Seven;return (int)value;"));
        yield return Case("nested_enum", "namespace Models{public struct Outer{public enum Kind{Seven=7}}}", "using O=Models.Outer;using E=Models.Outer.Kind;" + ProgramSource("E value=O.Kind.Seven;return (int)value;"));
        yield return Case("record", "namespace Models{public readonly record struct Item(int Value);}", "using I=Models.Item;" + ProgramSource("I item=new(7);return item.Value;"));
        yield return Case("static_method", "namespace Helpers{public static class Numbers{public static int Seven()=>7;public static T Keep<T>(T x)=>x;}}", "using N=Helpers.Numbers;" + ProgramSource("return N.Keep(N.Seven());"));
        yield return Case("method_group", "namespace Helpers{public static class Numbers{public static int Seven()=>7;}}", "using N=Helpers.Numbers;" + ProgramSource("var read=N.Seven;return read();"));
        yield return Case("constant", "namespace Models{public struct Item{public const int Seven=7;}}", "using I=Models.Item;" + ProgramSource("return I.Seven;"));
        yield return Case("nameof", Models, "using I=Models.Item;using M=Models;" + ProgramSource("return nameof(I)==\"I\"&&nameof(M)==\"M\"&&nameof(M.Item)==\"Item\"?7:0;"));
        yield return Case("nameof_builtin_namespace", Models, "using S=System;using I=Models.Item;" + ProgramSource("return nameof(S.Func<I>)==\"Func\"?7:0;"));
        yield return Case("outer_alias_target", "using M=Models;" + Models, "using M=Models;namespace App{using I=M.Item;" + ProgramSource("I x=new(){Value=7};return x.Value;") + "}");
        yield return Case("outer_colon_target", Models, "using M=Models;namespace App{using I=M::Item;" + ProgramSource("I x=new(){Value=7};return x.Value;") + "}");
        yield return Case("outer_type_alias", Models, "using I=Models.Item;namespace App{using J=I;" + ProgramSource("J x=new(){Value=7};return x.Value;") + "}");
        yield return Case("outer_import_target", Models, "using Models;namespace App{using I=Item;" + ProgramSource("I x=new(){Value=7};return x.Value;") + "}");
        yield return Case("outer_namespace_import", Models, "using M=Models;namespace App{using M;" + ProgramSource("Item x=new(){Value=7};return x.Value;") + "}");
        yield return Case("relative_target", "namespace App.Models{public struct Item{public int Value;}}", "namespace App{using I=Models.Item;" + ProgramSource("I x=new(){Value=7};return x.Value;") + "}");
        yield return Case("inner_alias", Models + "namespace Other{public struct Item{public int Read()=>99;}}", "using I=Other.Item;namespace App{using I=Models.Item;" + ProgramSource("I x=new(){Value=7};return x.Read();") + "}");
        yield return Case("inner_type", Models, "using Item=Models.Item;namespace App{struct Item{public int Read()=>7;}" + ProgramSource("Item x=new();return x.Read();") + "}");
        yield return Case("conflict_only_when_used", Models, "using Item=Models.Item;struct Item{}" + ProgramSource("return 7;"));
        yield return Case("colon_ignores_conflicting_namespace", Models + "namespace M{}", "using M=Models;" + ProgramSource("M::Item x=new(){Value=7};return x.Value;"));
        yield return Case("colon_ignores_value", Models, "using M=Models;" + ProgramSource("int M=99;M::Item x=new(){Value=7};return x.Value;"));
        yield return Case("generic_scope", Models, "using I=Models.Item;" + ProgramSource("return Read<int>(7);", "static int Read<T>(T ignored){I x=new(){Value=7};return x.Value;}"));
        yield return Case("type_parameter_precedence", Models, "using T=Models.Item;" + ProgramSource("return Keep(7);", "static T Keep<T>(T x)=>x;"));
        yield return Case("owned", "namespace Models{public class Leaf{public int Value;}}", "using L=Models.Leaf;" + ProgramSource("L value=Create();return value.Value;", "static L Create()=>new(){Value=7};"), 1);
        yield return Case("recursive_generic_owner", "namespace Models{public class Node<T>{public Node<T>? Next;public T Value;}}", "using N=Models.Node<int>;" + ProgramSource("N value=new(){Next=null,Value=7};return value.Value;"), 1);
        yield return Case("global_alias_in_inner_target", "global using M=Models;" + Models, "namespace App{using I=M.Item;" + ProgramSource("I x=new(){Value=7};return x.Value;") + "}");
        yield return Case("relative_namespace_alias", "namespace App.Models{public struct Item{public int Value;}}", "namespace App{using M=Models;" + ProgramSource("M.Item x=new(){Value=7};return x.Value;") + "}");
        yield return Case("namespace_extension", "namespace Helpers{public static class E{public static int Seven(this int x)=>x;}}", "using H=Helpers;namespace App{using H;" + ProgramSource("return 7.Seven();") + "}");
        yield return Case("target_scope_is_frozen", Models, "using I=Models.Item;namespace App{struct Item{public bool Value;}" + ProgramSource("return Read<int>();", "static int Read<T>(){I item=new(){Value=7};return item.Value;}") + "}");
        yield return Case("recursive_alias_field", "", "using N=Models.Node<int>;namespace Models{public class Node<T>{public N? Next;public T Value;}}" + ProgramSource("N value=new(){Next=null,Value=7};return value.Value;"), 1);
    }

    [Theory] [MemberData(nameof(Values))]
    public void Aliases_match_csharp_in_both_source_orders(string name, string definitions, string program, int allocations)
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
    [InlineData("using I=Missing;")]
    [InlineData("using A=Models;using I=A.Item;namespace Models{public struct Item{}}")]
    [InlineData("using Models;using I=Item;namespace Models{public struct Item{}}")]
    [InlineData("global using A=Models;using I=A.Item;namespace Models{public struct Item{}}")]
    [InlineData("using I=Models.Item;using I=Models.Item;namespace Models{public struct Item{}}")]
    [InlineData("global using I=Models.Item;using I=Models.Item;namespace Models{public struct Item{}}")]
    [InlineData("global using I=Models.Item;global using I=Models.Item;namespace Models{public struct Item{}}")]
    [InlineData("using M=string?;")]
    [InlineData("using M=System.Collections.Generic.List<int>?;")]
    [InlineData("using B=Models.Box<>;namespace Models{public struct Box<T>{}}")]
    [InlineData("using D=Models.Outer.Hidden;namespace Models{public struct Outer{private delegate int Hidden();}}")]
    [InlineData("using E=Models.Outer.Hidden;namespace Models{public struct Outer{private enum Hidden{}}}")]
    public void Invalid_targets_and_duplicate_declarations_are_rejected_even_when_unused(string declarations)
    {
        var source = declarations + ProgramSource("return 7;");
        AssertRejectedByBoth(source);
    }

    [Theory]
    [InlineData("using I=Models.Item;struct I{}", "I x=new();return 7;")]
    [InlineData("using M=Models;namespace M{}", "M.Item x=new();return 7;")]
    [InlineData("using I=Models.Item;", "I::Kind x=default;return 7;")]
    [InlineData("using I=Models.Item;", "I<int> x=new();return 7;")]
    [InlineData("using M=Models;", "Item x=new();return 7;")]
    [InlineData("using M=Models;", "return nameof(M::Item)==\"Item\"?7:0;")]
    [InlineData("using I=Models.Item;", "global::I x=new();return 7;")]
    [InlineData("using Action=Models;", "Action x=default;return 7;")]
    public void Conflicts_invalid_qualification_and_namespace_aliases_do_not_bind_as_imports(string declarations, string body) =>
        AssertRejectedByBoth(declarations + Models + ProgramSource(body));

    private static void AssertRejectedByBoth(string source)
    {
        var reference = CSharpCompilation.Create("InvalidAlias", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = Compilation.Create(new SourceFile("aliases.sp", source));
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("L value=new(){Value=7};L moved=value;return value.Value;", "OWN2001")]
    [InlineData("L value;return value.Value;", "SHP2001")]
    [InlineData("return L.Secret;", "SHP1006")]
    public void Aliases_keep_ownership_initialization_and_access_checks(string body, string code)
    {
        var compilation = Compilation.Create(new SourceFile("aliases.sp", "using L=Models.Leaf;namespace Models{public class Leaf{public int Value;private const int Secret=7;}}" + ProgramSource(body)));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Ordinary_aliases_stay_in_their_file_and_compilation()
    {
        var program = ProgramSource("I item=new(){Value=7};return item.Value;");
        var local = Compilation.Create(new SourceFile("definitions.sp", "using I=Models.Item;" + Models), new SourceFile("program.sp", program));
        Assert.False(local.Success);
        var global = Compilation.Create(new SourceFile("definitions.sp", "global using I=Models.Item;" + Models), new SourceFile("program.sp", program));
        Assert.True(global.Success, string.Join("\n", global.Diagnostics));
        Assert.Equal(7, global.Interpret());
        var separate = Compilation.Create(new SourceFile("definitions.sp", Models), new SourceFile("program.sp", program));
        Assert.False(separate.Success);
    }

    [Fact]
    public void Compiler_attribute_namespace_aliases_preserve_borrow_contracts()
    {
        const string imports = "global using CS=System.Runtime.CompilerServices;global using S=Sharpest.CompilerServices;";
        var program = ProgramSource("Item item=new();int value=7;return Read(in item,in value);",
            "[CS.MethodImpl(CS.MethodImplOptions.NoInlining)]static ref readonly int Read<T>(in T item,in int value)where T:I=>ref item.Read(in value);") +
            "interface I{[S.ReadOnlyReceiver][return:S.BorrowedFrom(\"value\")]ref readonly int Read(in int value);}readonly struct Item:I{public ref readonly int Read(in int other)=>ref other;}";
        const string support = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(program, imports + support));
        var compilation = Compilation.Create(new SourceFile("aliases.sp", imports), new SourceFile("program.sp", program));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.Contains(compilation.Hir!.Functions, function => function.Symbol.NoInlining);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("using O=Sharpest.Option<int>;", "O x=O.Some(7);return x.Unwrap();", 0)]
    [InlineData("using S=Sharpest;", "S.Option<int> x=S.Option<int>.Some(7);return x.Unwrap();", 0)]
    [InlineData("using O=Sharpest.Option<int>;", "O x=O.None;return x.IsNone?7:0;", 0)]
    [InlineData("using R=Sharpest.Result<int,int>;", "R x=R.Err(7);return x.UnwrapErr();", 0)]
    [InlineData("using Text=string;", "Text text=Text.FromUtf8(new byte[]{55}).Unwrap();return text.ByteLength==1?7:0;", 1)]
    public void Existing_sharpest_factories_work_through_aliases(string declarations, string body, int allocations)
    {
        var compilation = Compilation.Create(new SourceFile("aliases.sp", declarations + ProgramSource(body)));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("using I=Missing;", "SHP0002")]
    [InlineData("using I=Models.Item;using I=Models.Item;", "SHP1003")]
    [InlineData("global using I=Models.Item;using System;global using M=Models;", "SHP1004")]
    [InlineData("using static Models.Missing;", "SHP1004")]
    [InlineData("using unsafe P=int*;", "SHP0002")]
    public void Declaration_errors_keep_the_alias_source_path(string declarations, string code)
    {
        var compilation = Compilation.Create(new SourceFile("aliases.sp", declarations + Models), new SourceFile("program.sp", ProgramSource("return 7;")));
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code && diagnostic.Location.Path == "aliases.sp");
    }
}
