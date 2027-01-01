using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MixedLambdaReturnTests
{
    private const string Attributes = "namespace Sharpest.CompilerServices{[System.AttributeUsage(System.AttributeTargets.ReturnValue)]public sealed class BorrowedFromAttribute(params string[] sources):System.Attribute{}}";
    private const string Types = "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref T Alias<T>(ref int item);delegate T Value<T>(ref int item);";
    private const string Picks = "static T Pick<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}static T Pick<T>(Value<T> read)where T:unmanaged{int value=7;return read(ref value);}";
    private static string Source(string body, string methods, string types = Types) =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = Picks, string types = Types, int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("reference_expression", "return Pick((ref int item)=>ref item);");
        yield return Case("value_expression", "return Pick((ref int item)=>item);");
        yield return Case("reference_block", "return Pick((ref int item)=>{return ref item;});");
        yield return Case("value_block", "return Pick((ref int item)=>{return item;});");
        yield return Case("reference_static", "return Pick(static (ref int item)=>ref item);");
        yield return Case("named", "return Pick(read:(ref int item)=>ref item);");
        yield return Case("multiple_returns", "return Pick((ref int item)=>{if(item==7)return ref item;return ref item;});");
        yield return Case("local_value_function", "return Pick((ref int item)=>{static int Read(){return 0;}int zero=Read();return ref item;});");
        yield return Case("local_reference_function", "return Pick((ref int item)=>{static ref int Same(ref int input){return ref input;}return Same(ref item);});");
        yield return Case("nested_value_lambda", "return Pick((ref int item)=>{Func<int> zero=()=>{return 0;};zero();return ref item;});");
        yield return Case("nested_reference_lambda", "return Pick((ref int item)=>{Alias<int> same=(ref int input)=>{return ref input;};return same(ref item);});");
        yield return Case("tuple", "return Read(((ref int item)=>ref item,0));", "static T Read<T>((Alias<T>,int) input)where T:unmanaged{int value=7;return input.Item1(ref value);}static T Read<T>((Value<T>,int) input)where T:unmanaged{int value=0;return input.Item1(ref value);}");
        yield return Case("ordinary_reference", "return Read((ref int item)=>ref item);", "static int Read(Alias<int> read){int value=7;return read(ref value);}static int Read(Value<int> read)=>0;");
        yield return Case("ordinary_value", "return Read((ref int item)=>item);", "static int Read(Alias<int> read)=>0;static int Read(Value<int> read){int value=7;return read(ref value);}");
        yield return Case("constructor", "Reader value=new((ref int item)=>ref item);return value.Result;", "", Types+"struct Reader{public int Result;public Reader(Alias<int> read){int value=7;Result=read(ref value);}public Reader(Value<int> read){Result=0;}}");
        yield return Case("conditional", "bool flag=true;return Read(flag?((ref int item)=>ref item):((ref int item)=>ref item));", "static int Read(Alias<int> read){int value=7;return read(ref value);}static int Read(Value<int> read)=>0;");
        yield return Case("switch", "int key=0;return Read(key switch{0=>(ref int item)=>ref item,_=>(ref int item)=>ref item});", "static int Read(Alias<int> read){int value=7;return read(ref value);}static int Read(Value<int> read)=>0;");
        yield return Case("readonly", "return Read(item=>ref item[0]);", "static T Read<T>(View<T> read)where T:unmanaged{int[] values=[7];return read(values);}static T Read<T>(Func<bool,T> read)=>read(false);", "[return:Sharpest.CompilerServices.BorrowedFrom(\"items\")]delegate ref readonly T View<T>(ReadOnlySpan<int> items);", 1);
        yield return Case("partial_ordinary", "return Read((ref int item)=>ref item);", "static T Read<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}static int Read(Value<bool> read)=>0;");
        yield return Case("instance", "Reader reader=new();return reader.Read((ref int item)=>ref item);", "", Types+"struct Reader{public T Read<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}public T Read<T>(Value<T> read)where T:unmanaged{int value=0;return read(ref value);}}");
        yield return Case("extension", "return 7.Read((ref int item)=>ref item);", "", Types+"static class Extensions{public static T Read<T>(this int value,Alias<T> read)where T:unmanaged=>read(ref value);public static T Read<T>(this int value,Value<T> read)where T:unmanaged=>read(ref value);}");
        yield return Case("owned_value", "return Read((ref int item)=>new Leaf{Value=item}).Value;", "static int Read<T>(Alias<T> read)where T:class=>0;static T Read<T>(Value<T> read)where T:class{int value=7;return read(ref value);}", allocations: 1);
        yield return Case("reference_write", "var read=Keep((ref int item)=>ref item);int value=0;read(ref value)=7;return value;", "static Alias<T> Keep<T>(Alias<T> read)=>read;static Value<T> Keep<T>(Value<T> read)=>read;");
        yield return Case("argument_once", "int trace=0;int result=Read((ref int item)=>ref item,Next(ref trace));return result+trace;", "static int Next(ref int trace){trace++;return 6;}static T Read<T>(Alias<T> read,int value)where T:unmanaged=>read(ref value);static T Read<T>(Value<T> read,int value)where T:unmanaged=>read(ref value);");
        yield return Case("reversed_declarations", "return Pick((ref int item)=>ref item);", "static T Pick<T>(Value<T> read)where T:unmanaged{int value=7;return read(ref value);}static T Pick<T>(Alias<T> read)where T:unmanaged{int value=7;return read(ref value);}");
        yield return Case("explicit_types", "return Pick<int>((ref int item)=>ref item);");
        yield return Case("void_return", "return Read((ref int item)=>{item=7;return;});", "static int Read(Work read){int value=0;read(ref value);return value;}static int Read(Alias<int> read)=>0;", Types+"delegate void Work(ref int item);");
        yield return Case("generic_body_frozen", "return Forward(7);", "static ref T Same<T>(ref T item)=>ref item;static ref int Same(ref int item){item=0;return ref item;}static T Forward<T>(T value)where T:unmanaged=>Read((ref T item)=>ref Same(ref item),value);static U Read<T,U>(Access<T,U> read,T value)where T:unmanaged where U:unmanaged=>read(ref value);static U Read<T,U>(Copy<T,U> read,T value)where T:unmanaged where U:unmanaged=>read(ref value);", "[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref U Access<T,U>(ref T item);delegate U Copy<T,U>(ref T item);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Return_shape_selects_compatible_targets(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source, Attributes));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        if (name is "reference_expression" or "value_expression" or "partial_ordinary")
            Assert.Single(compilation.Hir!.Functions, body => body.Symbol.Name.StartsWith("<lambda", StringComparison.Ordinal));
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("return Pick((ref int item)=>{if(item==7)return ref item;return item;});", Picks, Types)]
    [InlineData("return Read((ref int item)=>{while(true){}});", "static int Read(Alias<int> read)=>7;static int Read(Value<int> read)=>0;", Types)]
    [InlineData("return Read((ref int item)=>ref item);", "static int Read(Alias<int> read)=>7;static int Read(Other read)=>0;", Types+"[return:Sharpest.CompilerServices.BorrowedFrom(\"item\")]delegate ref readonly int Other(ref int item);")]
    [InlineData("return Pick((ref int item)=>ref (item+1));", Picks, Types)]
    [InlineData("return Read((ref int item)=>{static int Other(){return 7;}while(true){}});", "static int Read(Alias<int> read)=>7;static int Read(Value<int> read)=>0;", Types)]
    [InlineData("return Pick(int (ref int item)=>{return ref item;});", Picks, Types)]
    public void Invalid_bodies_and_unresolved_modes_are_rejected(string body, string methods, string types)
    {
        var source = Source(body, methods, types);
        var reference = CSharpCompilation.Create("InvalidMixedLambdaReturn",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("int saved=7;return Pick((ref int item)=>saved);", "SHP3058")]
    [InlineData("return Pick((ref int item)=>{int saved=7;return ref saved;});", "SHP3010")]
    [InlineData("return Pick((ref int item)=>{int saved;return saved;});", "SHP2001")]
    public void Selected_body_preserves_safety(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, Picks));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is "reference_write" or "owned_value")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_selected_mode_preserves_addresses_and_ownership(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name+".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }
}
