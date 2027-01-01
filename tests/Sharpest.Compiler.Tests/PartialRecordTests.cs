using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class PartialRecordTests
{
    private const string AttributeDefinition = "namespace Sharpest.CompilerServices{public sealed class ReadOnlyReceiverAttribute:System.Attribute{}}";
    private static Compilation Compile(string[] sources) => Compilation.Create(sources.Select((text, index) =>
        new SourceFile($"record-part{index}.sp", text)).ToArray());

    private static bool CSharpAccepts(string[] sources) => !CSharpCompilation.Create("PartialRecordReference",
        sources.Append(AttributeDefinition).Select(text => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp12))),
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true))
        .GetDiagnostics().Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

    public static IEnumerable<object[]> Shared()
    {
        object[] Case(string name, params string[] sources) => [name, sources];
        yield return Case("positional_members",
            "readonly partial record struct Pair(int A,int B);",
            "readonly partial record struct Pair{public int Sum()=>A+B;}static class Program{static int Main()=>new Pair(3,4).Sum();}");
        yield return Case("readonly_merged",
            "partial record struct Pair(int A,int B);",
            "readonly partial record struct Pair{public int Sum()=>A+B;}static class Program{static int Main()=>new Pair(3,4).Sum();}");
        yield return Case("positional_alias_scope",
            "using Code=short;namespace Model;readonly partial record struct Packet(Code Value);",
            "using Code=int;namespace Model{readonly partial record struct Packet{public Code Read()=>Value;}}static class Program{static int Main()=>new Model.Packet(7).Read();}");
        yield return Case("positional_namespace_import",
            "using Codes;namespace Model{readonly partial record struct Packet(Code Value);}namespace Codes{enum Code:short{Ready=7}}",
            "namespace Model{readonly partial record struct Packet{public int Read()=>(int)Value;}}static class Program{static int Main()=>new Model.Packet(Codes.Code.Ready).Read();}");
        yield return Case("default_in_positional_scope",
            "using Code=short;namespace Model;readonly partial record struct Packet(Code Value=3,int Tag=4);",
            "namespace Model{readonly partial record struct Packet{public int Read()=>Value+Tag;}}static class Program{static int Main()=>new Model.Packet(Tag:4).Read();}");
        yield return Case("default_constant_other_part",
            "readonly partial record struct Packet(int Value=Packet.Seed,int Tag=0);",
            "readonly partial record struct Packet{const int Seed=7;}static class Program{static int Main()=>new Packet(Tag:0).Value;}");
        yield return Case("generic_constraint_later",
            "readonly partial record struct Box<T>(T Value);",
            "readonly partial record struct Box<T>where T:unmanaged{public T Read()=>Value;}static class Program{static int Main()=>new Box<int>(7).Read();}");
        yield return Case("generic_constraints_equivalent",
            "readonly partial record struct Pair<T,U>(T First,U Second)where T:unmanaged where U:unmanaged;",
            "readonly partial record struct Pair<T,U>where U:unmanaged where T:unmanaged{public T Read()=>First;}static class Program{static int Main()=>new Pair<int,int>(7,0).Read();}");
        yield return Case("generic_interface_constraint_alias",
            "using Contract=Contracts.I;readonly partial record struct Box<T>(T Value)where T:Contract;namespace Contracts{interface I{[Sharpest.CompilerServices.ReadOnlyReceiver]int Read();}}",
            "using Other=Contracts.I;readonly partial record struct Box<T>where T:Other{public int Read()=>Value.Read();}struct Item:Contracts.I{public readonly int Read()=>7;}static class Program{static int Main()=>new Box<Item>(new Item()).Read();}");
        yield return Case("interfaces_across_parts",
            "interface I{int First();}readonly partial record struct Pair(int A,int B):I{public int First()=>A;}",
            "interface J{int Second();}readonly partial record struct Pair:I,J{public int Second()=>B;}static class Program{static int Read<T>(T value)where T:I,J=>value.First()+value.Second();static int Main()=>Read(new Pair(3,4));}");
        yield return Case("positional_interface_property",
            "interface I{int Value{get;}}readonly partial record struct Number(int Value);",
            "readonly partial record struct Number:I;static class Program{static int Read<T>(ref T value)where T:I=>value.Value;static int Main(){Number value=new(7);return Read(ref value);}}");
        yield return Case("default_alias_query",
            "using Code=short;readonly partial record struct Packet(Code Value=(Code)sizeof(Code),int Tag=5);",
            "using Code=int;readonly partial record struct Packet{public Code Read()=>Value+Tag;}static class Program{static int Main()=>new Packet(Tag:5).Read();}");
        yield return Case("alias_unchecked_default",
            "using Code=sbyte;readonly partial record struct Packet(Code Value=unchecked((Code)255),int Tag=8);",
            "using Code=byte;readonly partial record struct Packet{public int Read()=>Value+Tag;}static class Program{static int Main()=>new Packet(Tag:8).Read();}");
        yield return Case("alias_bool_default",
            "using Flag=bool;readonly partial record struct Packet(Flag Value=default(Flag),int Tag=7);",
            "using Flag=int;readonly partial record struct Packet{public int Read()=>Value?0:Tag;}static class Program{static int Main()=>new Packet(Tag:7).Read();}");
        yield return Case("generic_interface",
            "interface I<T>{T Read();}readonly partial record struct Box<T>(T Value)where T:unmanaged;",
            "readonly partial record struct Box<T>:I<T>{public T Read()=>Value;}static class Program{static int Read<T>(T value)where T:I<int> =>value.Read();static int Main()=>Read(new Box<int>(7));}");
        yield return Case("with_equality_hash",
            "readonly partial record struct Pair(int A,int B);",
            "readonly partial record struct Pair{public int Read()=>A+B;}static class Program{static int Main(){Pair a=new(1,4);Pair b=a with{A=3};return b==new Pair(3,4)&&b.Equals(new Pair(3,4))&&b.GetHashCode()==new Pair(3,4).GetHashCode()?b.Read():0;}}");
        yield return Case("explicit_deconstruct",
            "readonly partial record struct Pair(int A,int B);",
            "readonly partial record struct Pair{public void Deconstruct(out int first,out int second){first=A+1;second=B-1;}}static class Program{static int Main(){Pair pair=new(3,4);var(a,b)=pair;return a+b;}}");
        yield return Case("overloads",
            "readonly partial record struct Number(int Value){public int Read()=>Value;}",
            "readonly partial record struct Number{public int Read(int extra)=>Value+extra;public U Echo<U>(U value)=>value;}static class Program{static int Main(){Number value=new(3);return value.Read()+value.Echo(value.Read(1));}}");
        yield return Case("conversions_and_operators",
            "readonly partial record struct Number(int Value){public static implicit operator Number(int value)=>new(value);}",
            "readonly partial record struct Number{public static Number operator +(Number a,Number b)=>new(a.Value+b.Value);}static class Program{static int Main(){Number a=3;Number b=4;return(a+b).Value;}}");
        yield return Case("nested_enum_and_constant",
            "readonly partial record struct Number(int Value){public int Read()=>Value+(int)Code.Ready;}",
            "readonly partial record struct Number{const int Seed=4;enum Code:short{Ready=Seed}}static class Program{static int Main()=>new Number(3).Read();}");
        yield return Case("nameof",
            "readonly partial record struct Number(int Value){public string Name()=>nameof(Read);}",
            "readonly partial record struct Number{public int Read()=>Value;}static class Program{static int Main(){Number value=new(7);return value.Name()==\"Read\"?value.Read():0;}}");
        yield return Case("using_static",
            "readonly partial record struct Number(int Value);",
            "readonly partial record struct Number{public static int Seven()=>7;}",
            "using static Number;static class Program{static int Main()=>Seven();}");
        yield return Case("tostring",
            "readonly partial record struct Number(int Value);",
            "readonly partial record struct Number{public override string ToString()=>$\"{Value}\";}static class Program{static int Main()=>new Number(7).ToString()==\"7\"?7:0;}");
        yield return Case("empty",
            "readonly partial record struct Empty;",
            "partial record struct Empty{public int Read()=>7;}static class Program{static int Main()=>new Empty().Read();}");
        yield return Case("same_file",
            "readonly partial record struct Number(int Value);partial record struct Number{public int Read()=>Value;}static class Program{static int Main()=>new Number(7).Read();}");
        yield return Case("single_part",
            "readonly partial record struct Number(int Value);static class Program{static int Main()=>new Number(7).Value;}");
    }

    [Theory] [MemberData(nameof(Shared))]
    public void Shared_records_preserve_behavior_in_both_source_orders(string name, string[] sources)
    {
        _ = name;
        foreach (var ordered in new[] { sources, sources.Reverse().ToArray() })
        {
            var reference = CSharpDifferentialTests.ExecuteCSharp(ordered[0], AttributeDefinition, allowUnsafe: true, additionalSources: ordered.Skip(1).ToArray());
            Assert.Equal(7, reference);
            var compilation = Compile(ordered);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(reference, compilation.Interpret());
            Assert.NotEmpty(compilation.EmitLlvm());
        }
    }

    [Theory]
    [InlineData("readonly partial record struct R(int A);", "readonly record struct R;")]
    [InlineData("readonly partial record struct R(int A);", "readonly partial record struct R(int B);")]
    [InlineData("readonly partial record struct R();", "readonly partial record struct R();")]
    [InlineData("readonly partial record struct R(int A);", "partial struct R;")]
    [InlineData("readonly partial record struct R(int A);", "partial record R;")]
    [InlineData("public readonly partial record struct R(int A);", "internal readonly partial record struct R;")]
    [InlineData("readonly partial record struct R<T>(T Value);", "readonly partial record struct R<U>;")]
    [InlineData("readonly partial record struct R<T>(T Value)where T:unmanaged;", "readonly partial record struct R<T>where T:class;")]
    [InlineData("readonly partial record struct R<T,U>(T A,U B)where T:unmanaged;", "readonly partial record struct R<T,U>where U:unmanaged;")]
    [InlineData("interface I{}readonly partial record struct R<T>(T Value)where T:I;", "readonly partial record struct R<T>where T:I,I;")]
    [InlineData("readonly partial record struct R(int Value);", "readonly partial record struct R{public short Value=>7;}")]
    [InlineData("readonly partial record struct R(int Value){public int Read()=>Value;}", "readonly partial record struct R{public int Read()=>7;}")]
    [InlineData("readonly partial record struct R(int Value){const int Seed=3;}", "readonly partial record struct R{const int Seed=4;}")]
    [InlineData("readonly partial record struct R(int Value);", "readonly partial record struct R{public int Value()=>7;}")]
    [InlineData("readonly partial record struct R(int Value);", "readonly partial record struct R{public void Deconstruct(out int result){} }")]
    [InlineData("readonly partial record struct R(int Value=Seed);", "readonly partial record struct R{const int Seed=7;}")]
    [InlineData("interface I{int Missing();}readonly partial record struct R(int Value):I;", "readonly partial record struct R;")]
    public void Incompatible_parts_and_members_are_rejected(string first, string second)
    {
        string[] sources = [first, second, "static class Program{static int Main()=>0;}"];
        Assert.False(CSharpAccepts(sources));
        foreach (var ordered in new[] { sources, sources.Reverse().ToArray() })
        {
            var compilation = Compile(ordered);
            Assert.False(compilation.Success);
            Assert.NotEmpty(compilation.Diagnostics);
        }
    }

    [Theory]
    [InlineData("using Code=short;readonly partial record struct R(Code Value);", "readonly partial record struct R{public Code Read()=>Value;}")]
    [InlineData("struct Item{public int Value;}unsafe readonly partial record struct R(int Value);", "readonly partial record struct R{public int Size()=>sizeof(Item);}")]
    public void File_imports_and_unsafe_context_do_not_leak(string first, string second)
    {
        string[] sources = [first, second, "static class Program{static int Main()=>0;}"];
        Assert.False(CSharpAccepts(sources));
        Assert.False(Compile(sources).Success);
    }

    [Theory]
    [InlineData("partial record struct R(int Value);", "partial record struct R;")]
    [InlineData("readonly partial record struct R(int Value);", "readonly partial record struct R{public int Extra;}")]
    [InlineData("readonly partial record struct R<T>(T Value);", "readonly partial record struct R<T>{enum State{Ready}}")]
    [InlineData("readonly partial record struct R(int Value);", "readonly partial record struct R{public R():this(7){}}")]
    [InlineData("readonly partial record struct R(int Value);", "[System.Obsolete]readonly partial record struct R;")]
    [InlineData("readonly partial record struct R<T>(T Value);", "readonly partial record struct R<out T>;")]
    [InlineData("readonly partial record struct R<T>(T Value);", "readonly partial record struct R<T>where Missing:struct;")]
    [InlineData("using Code=short;readonly partial record struct R<Code>(Code Value=(Code)7);", "readonly partial record struct R<Code>;")]
    public void Existing_record_and_parameter_limits_are_checked_in_every_part(string first, string second)
    {
        foreach (var ordered in new[] { new[] { first, second }, new[] { second, first } })
        {
            var compilation = Compile([.. ordered, "static class Program{static int Main()=>0;}"]);
            Assert.False(compilation.Success);
            Assert.NotEmpty(compilation.Diagnostics);
        }
    }

    [Fact]
    public void Explicit_positional_property_remains_an_existing_migration_limit()
    {
        string[] sources = ["readonly partial record struct R(int Value);",
            "readonly partial record struct R{public int Value=>7;}static class Program{static int Main()=>new R(3).Value;}"];
        Assert.True(CSharpAccepts(sources));
        Assert.False(Compile(sources).Success);
    }

    [Fact]
    public void Owned_record_members_release_once_and_keep_move_checks()
    {
        string[] sources = ["class Leaf{public int Value;}readonly partial record struct Packet(Leaf Item);",
            "readonly partial record struct Packet{public int Read()=>Item.Value;}static class Program{static int Take(Packet value)=>value.Read();static int Main(){Packet packet=new(new Leaf{Value=7});return Take(packet);}}"];
        var compilation = Compile(sources);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        sources[1] = sources[1].Replace("return Take(packet);", "int result=Take(packet);return result+packet.Read();");
        Assert.Contains(Compile(sources).Diagnostics, diagnostic => diagnostic.Code == "OWN2001");
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_partial_generic_record_has_one_complete_value_layout(bool optimize)
    {
        string[] sources = ["using Code=short;partial record struct Packet<T>(Code Kind,T Value)where T:unmanaged;",
            "readonly partial record struct Packet<T>{public T Read()=>Value;}",
            "static class Program{static unsafe int Size<T>()=>sizeof(T);static int Main(){Packet<int> packet=new(3,4);Packet<int> changed=packet with{Kind=4};return packet.Kind+packet.Read()==7&&changed.Kind==4&&Size<Packet<int>>()==8?0:1;}}"];
        var compilation = Compile(sources);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        var record = Assert.Single(compilation.Hir!.Types, type => type.Name == "Packet");
        Assert.True(record.IsReadOnlyRecord && record.IsCopy);
        Assert.Equal(8, TargetLayout.Get(record).Size);
        Assert.Equal(2, record.Fields.Count);
        Assert.All(record.Fields, field => Assert.Same(record, field.DeclaringType));
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "partial-records.exe"), optimize: optimize);
        Assert.Equal(0, (await ProcessRunner.RunAsync(built.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
