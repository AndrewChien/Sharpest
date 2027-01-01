using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PartialTypeTests
{
    private static Compilation Compile(string[] sources) => Compilation.Create(sources.Select((text, index) => new SourceFile($"part{index}.sp", text)).ToArray());

    private static bool CSharpAccepts(string[] sources) => !CSharpCompilation.Create("PartialTypeReference",
        sources.Select(text => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp12))),
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true))
        .GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);

    private static int Reference(string[] sources) => CSharpDifferentialTests.ExecuteCSharp(sources[0], allowUnsafe: true, additionalSources: sources.Skip(1).ToArray());

    public static IEnumerable<object[]> Shared()
    {
        object[] Case(string name, params string[] sources) => [name, sources];
        yield return Case("static_methods",
            "partial class Program{static int Main()=>Read();}",
            "static partial class Program{static int Read()=>7;}");
        yield return Case("fields_and_constructor",
            "partial class Item{public int First=3;public int Sum()=>First+Second;}",
            "partial class Item{public int Second=4;public Item(){Second+=First;}}static class Program{static int Main(){Item value=new();return value.Sum();}}");
        yield return Case("file_aliases",
            "using Leaf=Models.Left;namespace App{partial struct Pair{public Leaf First;public int Sum()=>First.Value+Second.Value;}}namespace Models{class Left{public int Value;}}",
            "using Leaf=Models.Right;namespace App{partial struct Pair{public Leaf Second;}}namespace Models{class Right{public int Value;}}static class Program{static int Main(){App.Pair value=new(){First=new(){Value=3},Second=new(){Value=4}};return value.Sum();}}");
        yield return Case("namespace_imports",
            "using First;namespace App;partial struct Pair{public Item A;public int Sum()=>A.Value+B.Value;}",
            "using Second;namespace App{partial struct Pair{public Item B;}}namespace First{struct Item{public int Value;}}namespace Second{struct Item{public int Value;}}static class Program{static int Main(){App.Pair value=new(){A=new(){Value=3},B=new(){Value=4}};return value.Sum();}}");
        yield return Case("constants_and_enum",
            "static partial class Program{const int Seed=3;static int Main()=>Read()+Seed;}",
            "static partial class Program{enum State:short{Ready=Seed+1}static int Read()=>(int)State.Ready;}");
        yield return Case("nested_delegate",
            "static partial class Program{delegate int ReadValue();static int Main(){ReadValue read=Seven;return read();}}",
            "static partial class Program{static int Seven()=>7;}");
        yield return Case("properties",
            "partial class Item{public int A{get;set;}public int Sum=>A+B;}",
            "partial class Item{public int B{get;init;}}static class Program{static int Main(){Item item=new(){A=3,B=4};return item.Sum;}}");
        yield return Case("readonly_merged",
            "partial struct Pair{public readonly int A;public Pair(int a,int b){A=a;B=b;}public int Sum()=>A+B;}",
            "readonly partial struct Pair{public readonly int B;}static class Program{static int Main(){Pair value=new(3,4);return value.Sum();}}");
        yield return Case("generic_constraints_later",
            "partial struct Box<T>{public T Value;public T Read()=>Value;}",
            "partial struct Box<T>where T:unmanaged{public int Tag;}static class Program{static int Main(){Box<int> value=new(){Value=7};return value.Read();}}");
        yield return Case("generic_constraints_repeated",
            "partial struct Box<T>where T:unmanaged{public T Value;}",
            "partial struct Box<T>where T:unmanaged{public T Read()=>Value;}static class Program{static int Main(){Box<int> value=new(){Value=7};return value.Read();}}");
        yield return Case("generic_parameter_constraints_reordered",
            "partial struct Pair<T,U>where T:unmanaged where U:unmanaged{public T First;}",
            "partial struct Pair<T,U>where U:unmanaged where T:unmanaged{public U Second;}static class Program{static int Main(){Pair<int,int> value=new(){First=3,Second=4};return value.First+value.Second;}}");
        yield return Case("ref_modifier_merged",
            "readonly ref partial struct View{public readonly System.ReadOnlySpan<int> Data;public View(System.ReadOnlySpan<int> data){Data=data;}}",
            "readonly partial struct View{public int Read()=>Data[0];}static class Program{static int Main(){int[] values=[7];View value=new(values);return value.Read();}}");
        yield return Case("interface_parts",
            "partial interface I{int First();}partial struct Item:I{public int First()=>3;}",
            "partial interface I{int Second();}partial struct Item:I{public int Second()=>4;}static class Program{static int Read<T>(T value)where T:I=>value.First()+value.Second();static int Main()=>Read(new Item());}");
        yield return Case("interfaces_from_different_parts",
            "interface I{int First();}partial struct Item:I{public int First()=>3;}",
            "interface J{int Second();}partial struct Item:J{public int Second()=>4;}static class Program{static int Read<T>(T value)where T:I,J=>value.First()+value.Second();static int Main()=>Read(new Item());}");
        yield return Case("equivalent_alias_constraints",
            "using Contract=Contracts.I;namespace App{partial struct Box<T>where T:Contract{public int Read(T value)=>value.Read();}}namespace Contracts{interface I{int Read();}}",
            "using Other=Contracts.I;namespace App{partial struct Box<T>where T:Other{public int Tag;}}struct Item:Contracts.I{public int Read()=>7;}static class Program{static int Main(){App.Box<Item> box=default;return box.Read(new Item());}}");
        yield return Case("generic_class_constructor_later",
            "partial class Box<T>where T:unmanaged{public T Value;}",
            "partial class Box<T>{public Box(T value){Value=value;}public T Read()=>Value;}static class Program{static int Main(){Box<int> value=new(7);return value.Read();}}");
        yield return Case("operators",
            "partial struct Number{public int Value;public static Number operator +(Number a,Number b)=>new(){Value=a.Value+b.Value};}",
            "partial struct Number{public static implicit operator Number(int value)=>new(){Value=value};}static class Program{static int Main(){Number a=3;Number b=4;return (a+b).Value;}}");
        yield return Case("static_imports",
            "static partial class Helpers{public static int First()=>3;}",
            "static partial class Helpers{public static int Second()=>4;}",
            "using static Helpers;static class Program{static int Main()=>First()+Second();}");
        yield return Case("nameof_other_part",
            "static partial class Program{static int Main()=>nameof(Seven)==\"Seven\"?7:0;}",
            "static partial class Program{static int Seven()=>7;}");
        yield return Case("arity_identity",
            "partial struct Box{public int Value;}partial struct Box<T>where T:unmanaged{public T Value;}",
            "partial struct Box{public int Read()=>Value;}partial struct Box<T>{public T Read()=>Value;}static class Program{static int Main(){Box first=new(){Value=3};Box<int> second=new(){Value=4};return first.Read()+second.Read();}}");
        yield return Case("same_file_parts", "partial struct Pair{public int A;}partial struct Pair{public int B;}static class Program{static int Main(){Pair value=new(){A=3,B=4};return value.A+value.B;}}");
        yield return Case("single_part", "partial class Program{static int Main()=>7;}");
        yield return Case("ref_struct",
            "readonly ref partial struct View{public readonly System.ReadOnlySpan<int> Data;public View(System.ReadOnlySpan<int> data){Data=data;}public int First=>Data[0];}",
            "readonly ref partial struct View{public int Last=>Data[Data.Length-1];}static class Program{static int Main(){int[] values=[3,4];View view=new(values);return view.First+view.Last;}}");
        yield return Case("generic_default_constructor_constraint",
            "partial class Item{public int Value=7;}",
            "partial class Item{public Item(){}}static class Program{static T Make<T>()where T:new()=>new T();static int Main(){Item value=Make<Item>();return value.Value;}}");
    }

    [Theory] [MemberData(nameof(Shared))]
    public void Partial_members_keep_their_source_context_and_match_csharp(string name, string[] sources)
    {
        _ = name;
        foreach (var ordered in new[] { sources, sources.Reverse().ToArray() })
        {
            var expected = Reference(ordered);
            var compilation = Compile(ordered);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(expected, compilation.Interpret());
            Assert.Equal(compilation.Hir!.Types.Count, compilation.Hir.Types.Select(type => type.FullName).Distinct().Count());
            compilation.EmitLlvm();
        }
    }

    [Theory]
    [InlineData("partial class Item{}", "class Item{}")]
    [InlineData("public partial class Item{}", "internal partial class Item{}")]
    [InlineData("partial class Item{}", "partial struct Item{}")]
    [InlineData("partial struct Item<T>{}", "partial struct Item<U>{}")]
    [InlineData("partial struct Item<T>where T:class{}", "partial struct Item<T>where T:struct{}")]
    [InlineData("partial class Item<T>where T:new(){}", "partial class Item<T>where T:class{}")]
    [InlineData("interface I{}interface J{}partial class Item<T>where T:I{}", "partial class Item<T>where T:J{}")]
    [InlineData("interface I{}partial class Item<T>where T:I{}", "partial class Item<T>where T:I,I{}")]
    [InlineData("partial class Item{public int Value;}", "partial class Item{public int Value;}")]
    [InlineData("partial class Item{public int Value;}", "partial class Item{public int Value=>7;}")]
    [InlineData("static partial class Item{static int Read()=>3;}", "static partial class Item{static int Read()=>4;}")]
    [InlineData("partial class Item{const int Value=3;}", "partial class Item{const int Value=4;}")]
    [InlineData("static partial class Item{}", "sealed partial class Item{}")]
    [InlineData("partial struct Pair<T,U>where T:unmanaged{}", "partial struct Pair<T,U>where U:unmanaged{}")]
    [InlineData("interface I{int First();int Second();}partial struct Item:I{public int First()=>3;}", "partial struct Item{}")]
    public void Incompatible_parts_and_duplicate_members_are_rejected(string first, string second)
    {
        string[] sources = [first, second, "static class Program{static int Main()=>0;}"];
        Assert.False(CSharpAccepts(sources));
        var compilation = Compile(sources);
        Assert.False(compilation.Success);
        Assert.NotEmpty(compilation.Diagnostics);
    }

    [Theory]
    [InlineData("using Models;namespace Models{struct Leaf{public int Value;}}partial struct Item{public Leaf Value;}", "partial struct Item{public Leaf Other;}")]
    [InlineData("struct Packet{public int Value;}unsafe partial class Item{static int First()=>sizeof(Packet);}", "partial class Item{static int Second()=>sizeof(Packet);}")]
    [InlineData("using Alias=int;partial struct Item{public Alias Value;}", "partial struct Item{public Alias Other;}")]
    public void Imports_aliases_and_unsafe_context_do_not_leak_between_parts(string first, string second)
    {
        string[] sources = [first, second, "static class Program{static int Main()=>0;}"];
        Assert.False(CSharpAccepts(sources));
        Assert.False(Compile(sources).Success);
    }

    [Fact]
    public void Owned_fields_across_parts_are_released_once_and_moved_values_stay_invalid()
    {
        string[] sources = ["class Leaf{public int Value;}partial struct Pair{public Leaf First;}",
            "partial struct Pair{public Leaf Second;}static class Program{static int Take(Pair value)=>value.First.Value+value.Second.Value;static int Main(){Pair pair=new(){First=new(){Value=3},Second=new(){Value=4}};return Take(pair);}}"];
        var compilation = Compile(sources);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(2, result.AllocationCount);
        Assert.Equal(2, result.DropCount);
        sources[1] = sources[1].Replace("return Take(pair);", "int value=Take(pair);return value+pair.First.Value;");
        Assert.Contains(Compile(sources).Diagnostics, diagnostic => diagnostic.Code == "OWN2001");
    }

    [Fact]
    public void Unknown_constraint_parameters_and_unimplemented_partial_forms_are_diagnosed()
    {
        Assert.False(Compile(["partial struct Box<T>{}", "partial struct Box<T>where Missing:struct{}static class Program{static int Main()=>0;}"]).Success);
        Assert.False(Compile(["partial class Program{static partial void Hook();static int Main()=>0;}"]).Success);
        Assert.Contains(Compile(["partial interface I<T>{}", "partial interface I<out T>{}static class Program{static int Main()=>0;}"]).Diagnostics,
            diagnostic => diagnostic.Code == "SHP3038");
        Assert.False(Compile(["readonly partial record struct Pair(int A);static class Program{static int Main()=>0;}"]).Success);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_partial_generic_struct_keeps_layout_and_member_identity(bool optimize)
    {
        string[] sources = ["using Number=short;partial struct Packet<T>where T:unmanaged{public Number Code;public T Value;}",
            "partial struct Packet<T>{public Packet(short code,T value){Code=code;Value=value;}public T Read()=>Value;}",
            "static class Program{static unsafe int Size<T>()=>sizeof(T);static int Main(){Packet<int> packet=new(3,4);return packet.Code+packet.Read()==7&&Size<Packet<int>>()==8?0:1;}}"];
        var compilation = Compile(sources);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(0, compilation.Interpret());
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "partial-types.exe"), optimize: optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(built.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
