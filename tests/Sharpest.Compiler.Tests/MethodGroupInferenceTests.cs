using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class MethodGroupInferenceTests
{
    private static string Source(string body, string methods = "", string types = "") => """
        using System;
        using System.Collections.Generic;
        public delegate T Map<T>(T value);
        public delegate void Swap<T>(ref T left,ref T right);
        public delegate void Write<T>(T input,out T output);
        public delegate void Output<T>(out T output);
        public delegate T Read<T>(in T value);
        public class Leaf{public int Value;}
        public interface IEntry{int Read();}
        public struct Entry:IEntry{public int Value;public readonly int Read()=>Value;}
        """ + types + "static class Program{static T Identity<T>(T value)=>value;" + methods + "static int Main(){" + body + "}}";

    public static IEnumerable<object[]> Values()
    {
        yield return ["builtin", "Func<int,int> callback=Identity;return callback(7);", "", "", 0];
        yield return ["user", "Map<byte> callback=Identity;return callback((byte)7);", "", "", 0];
        yield return ["qualified", "Func<int,int> callback=Program.Identity;return callback(7);", "", "", 0];
        yield return ["multiple", "Func<int,byte,int> callback=First;return callback(7,(byte)3);", "static T First<T,U>(T value,U ignored)=>value;", "", 0];
        yield return ["array", "Func<int[],int[]> callback=Keep;int[] values=callback(new int[]{7});return values[0];", "static T[] Keep<T>(T[] values)=>values;", "", 1];
        yield return ["tuple", "Func<(int,byte),(int,byte)> callback=Keep;return callback((7,(byte)3)).Item1;", "static (T,U) Keep<T,U>((T,U) value)=>value;", "", 0];
        yield return ["nullable", "Func<int?,int?> callback=Keep;return callback(7).Value;", "static T? Keep<T>(T? value)where T:unmanaged=>value;", "", 0];
        yield return ["owned", "Map<Leaf> callback=Identity;Leaf result=callback(new(){Value=7});return result.Value;", "", "", 1];
        yield return ["class_constraint", "Map<Leaf> callback=Keep;Leaf result=callback(new(){Value=7});return result.Value;", "static T Keep<T>(T value)where T:class=>value;", "", 1];
        yield return ["struct_constraint", "Map<Entry> callback=Keep;return callback(new(){Value=7}).Read();", "static T Keep<T>(T value)where T:struct=>value;", "", 0];
        yield return ["interface_constraint", "Func<Entry,int> callback=ReadEntry;return callback(new(){Value=7});", "static int ReadEntry<T>(T value)where T:IEntry=>value.Read();", "", 0];
        yield return ["in", "Read<byte> callback=Copy;byte value=7;return callback(in value);", "static T Copy<T>(in T value)where T:unmanaged=>value;", "", 0];
        yield return ["ref", "Swap<int> callback=Exchange;int left=3;int right=7;callback(ref left,ref right);return left;", "static void Exchange<T>(ref T left,ref T right){T saved=left;left=right;right=saved;}", "", 0];
        yield return ["out", "Write<Leaf> callback=Make;callback(new(){Value=7},out Leaf result);return result.Value;", "static void Make<T>(T input,out T output){output=input;}", "", 1];
        yield return ["out_only", "Output<int> callback=Zero;callback(out int result);return result+7;", "static void Zero<T>(out T value)where T:unmanaged{value=default;}", "", 0];
        yield return ["action", "Action<Leaf> callback=Consume;callback(new(){Value=7});return 7;", "static void Consume<T>(T value){}", "", 1];
        yield return ["deferred", "return Apply(Identity,7);", "static T Apply<T>(Map<T> callback,T value)=>callback(value);", "", 0];
        yield return ["lambda_result", "Func<Func<int,int>> factory=static ()=>Identity;return factory()(7);", "", "", 0];
        yield return ["outer", "return Outer(7);", "static T Outer<T>(T value){Map<T> callback=Identity;return callback(value);}", "", 0];
        yield return ["local", "Map<int> callback=Keep;return callback(7);static U Keep<U>(U value)=>value;", "", "", 0];
        yield return ["outer_local", "return Outer(7);", "static T Outer<T>(T value){Func<T,bool,T> callback=Local;return callback(value,false);static T Local<U>(T input,U ignored)=>input;}", "", 0];
        yield return ["generic_owner", "Map<int> callback=Holder<byte>.Keep;return callback(7);", "", "public static class Holder<T>{public static U Keep<U>(U value)=>value;}", 0];
        yield return ["escaping_local", "return Make()(7);", "static Map<int> Make(){return Keep;static T Keep<T>(T value)=>value;}", "", 0];
        yield return ["nested_delegate", "Func<Func<int>,int> callback=Invoke;return callback(static ()=>7);", "static T Invoke<T>(Func<T> callback)=>callback();", "", 0];
        yield return ["nested_user_delegate", "Func<Map<int>,int,int> callback=Apply;return callback(static value=>value,7);", "static T Apply<T>(Map<T> callback,T value)=>callback(value);", "", 0];
        yield return ["constructor", "Map<int> callback=new Map<int>(Identity);return callback(7);", "", "", 0];
        yield return ["array_element", "Map<int>[] callbacks={Identity};return callbacks[0](7);", "", "", 1];
        yield return ["conditional", "bool first=true;Map<int> callback=first?Identity:Identity;return callback(7);", "", "", 0];
        yield return ["span_input", "Reader callback=Length;int[] values=new int[7];return callback(values);", "static int Length<T>(ReadOnlySpan<T> values)=>values.Length;", "public delegate int Reader(ReadOnlySpan<int> values);", 1];
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Values_and_resources_match_csharp(string name, string body, string methods, string types, int allocations)
    {
        _ = name;
        var source = Source(body, methods, types);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
    }

    public static IEnumerable<object[]> Native() => Values()
        .Where(row => (string)row[0] is "owned" or "ref" or "out" or "out_only" or "deferred" or "outer_local" or "generic_owner" or "escaping_local" or "nested_delegate")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], Source((string)row[1], (string)row[2], (string)row[3]), optimize }));

    [WindowsTheory]
    [MemberData(nameof(Native))]
    public async Task Native_method_groups_use_inferred_instances(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("Func<int> callback=Zero;return 0;", "static T Zero<T>()where T:unmanaged=>default;")]
    [InlineData("Func<int,int> callback=Keep;return 0;", "static int Keep<T>(int value)=>value;")]
    [InlineData("Func<int,byte,int> callback=Keep;return 0;", "static T Keep<T>(T first,T second)=>first;")]
    [InlineData("Func<int,int> callback=Keep;return 0;", "static T Keep<T>(T first,int count)=>first;")]
    public void Missing_or_conflicting_parameter_evidence_is_rejected_by_both_frontends(string body, string methods)
    {
        var source = Source(body, methods);
        var reference = CSharpCompilation.Create("MethodGroupInferenceReference",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3038");
    }

    [Theory]
    [InlineData("Func<int,byte> callback=Identity;return 0;", "", "SHP3058")]
    [InlineData("Action<int> callback=Change;return 0;", "static void Change<T>(ref T value){}", "SHP3058")]
    [InlineData("Map<int> callback=Keep;return 0;", "static T Keep<T>(T value)where T:class=>value;", "SHP3038")]
    [InlineData("Map<int> callback=Keep;return 0;", "static T Keep<T>(T value)where T:IEntry=>value;", "SHP3038")]
    [InlineData("Map<Leaf> callback=Keep;return 0;", "static T Keep<T>(T value)where T:unmanaged=>value;", "SHP3038")]
    [InlineData("return 0;", "static T Bad<T>(T value){Map<T> callback=Keep;return value;}static U Keep<U>(U value)where U:class=>value;", "SHP3038")]
    [InlineData("Map<int> callback=Bad;return 0;", "static T Bad<T>(T value){T copy=value;return value;}", "OWN2001")]
    [InlineData("Func<byte,int,int> callback=Mix;return 0;", "static int Mix<T>(T first,byte second)=>7;", "SHP3058")]
    [InlineData("Leaf value=new(){Value=7};Map<Leaf> callback=Identity;callback(value);return value.Value;", "", "OWN2001")]
    [InlineData("int outer=7;Map<int> callback=Keep;return 0;static T Keep<T>(T value){int copy=outer;return value;}", "", "SHP3058")]
    public void Inference_preserves_signatures_constraints_and_template_safety(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Fact]
    public void Inferred_explicit_and_direct_calls_share_one_concrete_instance()
    {
        var compilation = FrontendTests.Compile(Source("Func<int,int> first=Identity;Map<int> second=Identity<int>;return first(3)+second(4)+Identity(0);"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        var instance = Assert.Single(compilation.Hir!.Functions, f => f.Symbol.TypeArguments.Count != 0);
        Assert.Equal(TypeSymbol.Int, Assert.Single(instance.Symbol.TypeArguments));
        Assert.Equal(8, TargetLayout.Get(Assert.Single(compilation.Lir!.LayoutTypes.OfType<DelegateTypeSymbol>(), t => t.FullName == "Map<int>")).Size);
    }

    [Fact]
    public void Nested_delegate_inference_preserves_nominal_identity()
    {
        var source = Source("Func<Other<int>,int> callback=ReadMap;return 0;", "static int ReadMap<T>(Map<T> value)=>7;", "public delegate T Other<T>(T value);");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3038");
    }

    [Fact]
    public void Inferred_method_groups_preserve_private_access_checks()
    {
        var source = Source("Map<int> callback=Tools.Keep;return 0;", types: "public static class Tools{static T Keep<T>(T value)=>value;}");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP1006");
    }

    [Fact]
    public void Span_inference_does_not_insert_a_signature_adapter()
    {
        var source = Source("Reader callback=Length;return 0;", "static int Length<T>(ReadOnlySpan<T> values)=>values.Length;", "public delegate int Reader(Span<int> values);");
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, d => d.Code == "SHP3038");
    }
}
