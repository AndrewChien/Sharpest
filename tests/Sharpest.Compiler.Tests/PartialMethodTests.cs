using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PartialMethodTests
{
    private static Compilation Compile(params string[] sources) => Compilation.Create(sources.Select((source, index) => new SourceFile($"part{index}.sp", source)).ToArray());
    private static bool CSharpAccepts(string[] sources) => !CSharpCompilation.Create("PartialMethodReference",
        sources.Select(source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))),
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe:true)).GetDiagnostics()
        .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    public static IEnumerable<object[]> Shared()
    {
        object[] Case(string name, params string[] sources) => [name, sources];
        yield return Case("static_and_names", "static partial class Program{public static partial int Read(int value);static int Main()=>Read(value:7);}",
            "static partial class Program{public static partial int Read(int input)=>input;}");
        yield return Case("generic_renaming", "static partial class Program{private static partial T Echo<T>(T value)where T:unmanaged;static int Main()=>Echo(7);}",
            "static partial class Program{private static partial U Echo<U>(U input)where U:unmanaged=>input;}");
        yield return Case("generic_owner", "partial struct Box<T>where T:unmanaged{public T Value;public partial T Read();}",
            "partial struct Box<T>{public partial T Read()=>Value;}static class Program{static int Main(){Box<int> value=new(){Value=7};return value.Read();}}");
        yield return Case("body_aliases", "using Number=int;static partial class Program{private static partial Number Read(Number value);static int Main()=>Read(3);}",
            "using Number=long;static partial class Program{private static partial int Read(int other){Number local=4;return other+(int)local;}}");
        yield return Case("signature_aliases", "using Number=int;static partial class Program{private static partial Number Read(Number value);static int Main()=>Read(7);}",
            "using Other=int;static partial class Program{private static partial Other Read(Other input)=>input;}");
        yield return Case("defaults_from_definition", "static partial class Program{private static partial int Read(int value=7);static int Main()=>Read();}",
            "static partial class Program{private static partial int Read(int other=99)=>other;}");
        yield return Case("overloads", "static partial class Program{private static partial int Read(int value);private static partial int Read(bool value);static int Main()=>Read(3)+Read(true);}",
            "static partial class Program{private static partial int Read(bool other)=>other?4:0;private static partial int Read(int other)=>other;}");
        yield return Case("params", "static partial class Program{private static partial int Sum(params int[] values);static int Main()=>Sum(3,4);}",
            "static partial class Program{private static partial int Sum(params int[] input)=>input[0]+input[1];}");
        yield return Case("ref_out_and_ref_return", "static partial class Program{private static partial ref int Select(ref int value);private static partial void Set(out int value);static int Main(){int value;Set(out value);Select(ref value)+=3;return value;}}",
            "static partial class Program{private static partial ref int Select(ref int other)=>ref other;private static partial void Set(out int output){output=4;}}");
        yield return Case("erased_side_effects", "static partial class Program{static partial void Trace(int value);static partial void Generic<T>(T value);static int Change(ref int value){value=99;return 0;}static int Main(){int value=7;Trace(Change(ref value));Generic(Change(ref value));return value;}}");
        yield return Case("readonly_struct", "readonly partial struct Number{public readonly int Value;public Number(int value){Value=value;}public partial int Read();}",
            "readonly partial struct Number{public partial int Read()=>Value;}static class Program{static int Main(){Number value=new(7);return value.Read();}}");
        yield return Case("interface_implementation", "interface I{int Read();}partial struct Number:I{public partial int Read();}static class Program{static int Get<T>(T value)where T:I=>value.Read();static int Main()=>Get(new Number());}",
            "partial struct Number{public partial int Read()=>7;}");
        yield return Case("method_group", "static partial class Program{public static partial int Read(int value);static int Main(){System.Func<int,int> read=Read;return read(7);}}",
            "static partial class Program{public static partial int Read(int input)=>input;}");
        yield return Case("conditional_erasure", "partial class Hooks{partial void Trace(int value);static ref Hooks Get(ref Hooks value,ref int trace){trace=99;return ref value;}static int Change(ref int trace){trace=42;return trace;}public static int Run(){Hooks hooks=new();int trace=7;Get(ref hooks,ref trace)?.Trace(Change(ref trace));return trace;}}static class Program{static int Main()=>Hooks.Run();}");
        yield return Case("extension", "static partial class Extensions{public static partial int Read(this int value);}static class Program{static int Main()=>7.Read();}",
            "static partial class Extensions{public static partial int Read(this int input)=>input;}");
        yield return Case("record", "readonly partial record struct Number(int Value){public partial int Read();}",
            "readonly partial record struct Number{public partial int Read()=>Value;}static class Program{static int Main()=>new Number(7).Read();}");
        yield return Case("shadowed_owner_parameter", "partial struct Box<T>where T:unmanaged{private static unsafe partial int Read<T>(T value)where T:unmanaged;public static int Run()=>Read(7);}",
            "partial struct Box<T>{private static unsafe partial int Read<U>(U input)where U:unmanaged=>sizeof(T);}static class Program{static int Main()=>Box<long>.Run();}");
        yield return Case("constraints", "interface I{int Read();}struct Number:I{public int Read()=>7;}static partial class Program{private static partial int Read<T>(T value)where T:I;static int Main()=>Read(new Number());}",
            "static partial class Program{private static partial int Read<U>(U input)where U:I=>input.Read();}");
    }

    [Theory] [MemberData(nameof(Shared))]
    public void Paired_methods_and_erased_hooks_match_csharp_in_both_source_orders(string name, string[] sources)
    {
        _ = name;
        foreach (var ordered in new[] { sources, sources.Reverse().ToArray() })
        {
            var expected = CSharpDifferentialTests.ExecuteCSharp(ordered[0], allowUnsafe:true, additionalSources:ordered.Skip(1).ToArray());
            var compilation = Compile(ordered);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(expected, compilation.Interpret());
            Assert.NotEmpty(compilation.EmitLlvm());
        }
    }

    [Fact]
    public void Implementation_attributes_and_lexical_unsafe_context_are_preserved()
    {
        string[] sources=["static partial class Program{private static partial int Read();static int Main()=>Read();}",
            "using System.Runtime.CompilerServices;unsafe static partial class Program{[MethodImpl(MethodImplOptions.NoInlining)]private static partial int Read()=>sizeof(long);}"];
        Assert.Equal(8,CSharpDifferentialTests.ExecuteCSharp(sources[0],allowUnsafe:true,additionalSources:sources.Skip(1).ToArray()));
        var compilation=Compile(sources);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(8,compilation.Interpret());
        Assert.Contains(compilation.Hir!.Functions,method=>method.Symbol.SourceName=="Read" && method.Symbol.NoInlining);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Duplicate_attributes_across_parts_are_rejected()
    {
        string[] sources=["using System.Runtime.CompilerServices;partial class C{[MethodImpl(MethodImplOptions.NoInlining)]partial void Read();}",
            "using System.Runtime.CompilerServices;partial class C{[MethodImpl(MethodImplOptions.NoInlining)]partial void Read(){}}static class Program{static int Main()=>0;}"];
        Assert.False(CSharpAccepts(sources));
        Assert.False(Compile(sources).Success);
    }

    [Fact]
    public void Interface_partial_methods_remain_a_migration_limit()
    {
        string[] sources=["partial interface I{partial void Trace();}static class Program{static int Main()=>0;}"];
        Assert.True(CSharpAccepts(sources));
        Assert.Contains(Compile(sources).Diagnostics, diagnostic=>diagnostic.Code=="SHP3071");
    }

    [Fact]
    public void Missing_hooks_skip_receiver_arguments_and_owned_moves()
    {
        var source = """
            using System;
            class Item:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
            partial class Hooks{
                partial void Trace(Item value);
                public static ref Hooks Get(ref Hooks value,ref int trace){trace=99;return ref value;}
                public static int Run(){Hooks hooks=new();Item item=new(){Value=7};int trace=0;Get(ref hooks,ref trace).Trace(item);return item.Value+trace;}
            }
            static class Program{static int Main()=>Hooks.Run();}
            """;
        var compilation = Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal("7", result.StandardOutput);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.DoesNotContain(compilation.Lir!.Functions, function => function.Symbol.SourceName=="Trace");
        Assert.DoesNotContain(compilation.Lir.Functions.SelectMany(function=>function.Blocks).SelectMany(block=>block.Instructions),
            instruction=>instruction is LirCall call && call.Function.SourceName is "Get" or "Trace");
    }

    [Fact]
    public void Implementations_transfer_owning_values_and_keep_implementation_names()
    {
        var compilation = Compile(OwnedSources());
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("177", result.StandardOutput);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("partial class C{public partial int Read();}", "")]
    [InlineData("partial class C{private partial void Read();}", "")]
    [InlineData("partial class C{partial void Read();}", "partial class C{unsafe partial void Read(){}}")]
    [InlineData("partial class C{partial int Read();}", "")]
    [InlineData("partial class C{partial int Read();}", "partial class C{partial int Read()=>7;}")]
    [InlineData("partial class C{partial void Read(out int value);}", "partial class C{partial void Read(out int value){value=7;}}")]
    [InlineData("static partial class C{static partial void Read(this int value);}", "static partial class C{static partial void Read(int value){}}")]
    [InlineData("partial class C{partial void Read((int A,int B) value);}", "partial class C{partial void Read((int X,int B) value){}}")]
    [InlineData("partial class C{partial void Read(ref int value);}", "partial class C{partial void Read(ref int value=7){}}")]
    [InlineData("partial class C{partial void Read(int first,int second);}", "partial class C{partial void Read(int first=1,int second){}}")]
    [InlineData("partial class C{partial void Read(ref int value);}", "partial class C{partial void Read(ref in int value){}}")]
    [InlineData("partial class C{partial void Read(int first,int second);}", "partial class C{partial void Read(int first,int first){}}")]
    [InlineData("partial class C{partial void Read();}", "partial class C{partial void Read()where Missing:struct{}}")]
    [InlineData("partial class C{partial void Read(out int value);}", "")]
    [InlineData("partial class C{partial void Read(){}}", "")]
    [InlineData("class C{partial void Read();}", "")]
    [InlineData("partial class C{partial void Read();partial void Read();}", "")]
    [InlineData("partial class C{partial void Read();}", "partial class C{partial void Read(){}partial void Read(){}}")]
    [InlineData("partial class C{private partial int Read();}", "partial class C{public partial int Read()=>7;}")]
    [InlineData("partial class C{public partial int Read();}", "partial class C{public static partial int Read()=>7;}")]
    [InlineData("partial class C{public partial int Read(ref int value);}", "partial class C{public partial int Read(out int value){value=7;return 7;}}")]
    [InlineData("partial class C{public partial int Read();}", "partial class C{public partial long Read()=>7;}")]
    [InlineData("partial class C{partial void Read<T>(T value)where T:unmanaged;}", "partial class C{partial void Read<U>(U other)where U:class{}}")]
    [InlineData("partial class C{partial void Read(int value);}", "partial class C{partial void Read(string other){}}")]
    [InlineData("partial class C{partial void Read(scoped ref int value);}", "partial class C{partial void Read(ref int other){}}")]
    public void Inconsistent_pairs_and_required_implementations_are_rejected(string first, string second)
    {
        string[] sources = [first, second, "static class Program{static int Main()=>0;}"];
        Assert.False(CSharpAccepts(sources));
        var compilation = Compile(sources);
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [Theory]
    [InlineData("static partial class Program{static partial void Trace(int value);static int Main(){Trace(missing);return 0;}}")]
    [InlineData("static partial class Program{static partial void Trace(int value);static int Main(){Trace(true);return 0;}}")]
    [InlineData("static partial class Program{static partial void Trace();static int Main(){System.Action action=Trace;return 0;}}")]
    [InlineData("static partial class Program{static partial void Trace();static int Main(){var action=Trace;return 0;}}")]
    public void Erased_calls_still_require_valid_binding_and_cannot_form_delegates(string source)
    {
        Assert.False(CSharpAccepts([source]));
        Assert.False(Compile(source).Success);
    }

    [Fact]
    public void Implementation_imports_and_type_parameter_names_do_not_leak()
    {
        string[] unsafeSources=["struct Packet{public int Value;}unsafe static partial class Program{private static partial int Read();static int Main()=>Read();}",
            "static partial class Program{private static partial int Read()=>sizeof(Packet);}"];
        Assert.False(CSharpAccepts(unsafeSources));
        Assert.False(Compile(unsafeSources).Success);
        Assert.False(Compile("static partial class Program{private static partial T Read<T>(T value);static int Main()=>Read(7);}",
            "static partial class Program{private static partial U Read<U>(U input){T wrong=input;return wrong;}}").Success);
        Assert.False(Compile("using Number=int;static partial class Program{private static partial int Read();static int Main()=>Read();}",
            "static partial class Program{private static partial int Read(){Number value=7;return value;}}").Success);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_partial_methods_preserve_owning_values_and_erase_missing_hooks(bool optimize)
    {
        var compilation = Compile(OwnedSources());
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path,"partial-methods.exe"),optimize)
            .WaitAsync(TimeSpan.FromSeconds(30));
        var result = await ProcessRunner.RunAsync(build.ExecutablePath,[],TimeSpan.FromSeconds(5));
        Assert.Equal(0,result.ExitCode);
        Assert.Equal("177",result.StandardOutput);
    }

    private static string[] OwnedSources() => ["""
        using System;
        class Item:IDisposable{public int Value;public void Dispose(){Console.Write(Value);}}
        static partial class Program{
            static partial void Trace(Item value);
            private static partial Item Echo<T>(Item value,T tag)where T:unmanaged;
            static int Main(){Item value=new(){Value=7};Trace(value);Item result=Echo(value,1);Console.Write(result.Value);return 0;}
        }
        """, """
        static partial class Program{
            private static partial Item Echo<U>(Item input,U other)where U:unmanaged{Item unused=new(){Value=1};return input;}
        }
        """];
}
