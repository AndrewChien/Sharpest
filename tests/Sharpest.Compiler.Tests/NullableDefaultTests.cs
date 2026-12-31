using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class NullableDefaultTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;class Leaf{public int Value;}" + types + "static class Program{public static int Main(){" + body + "}" + methods + "}";
    private static object[] Case(string name, string body, string methods = "", string types = "", int allocations = 0) =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("present", "int? value=7;return value.GetValueOrDefault();");
        yield return Case("empty_zero", "int? value=null;return value.GetValueOrDefault()+7;");
        yield return Case("empty_fallback", "int? value=null;return value.GetValueOrDefault(7);");
        yield return Case("named", "int? value=null;return value.GetValueOrDefault(defaultValue:7);");
        yield return Case("byte_constant", "byte? value=null;byte result=value.GetValueOrDefault(7);return result;");
        yield return Case("char", "char? value=(char)7;char result=value.GetValueOrDefault();return result;");
        yield return Case("char_default", "char? value=null;return value.GetValueOrDefault()+(char)7;");
        yield return Case("bool", "bool? value=null;return value.GetValueOrDefault()?0:7;");
        yield return Case("enum", "E? value=null;return (int)value.GetValueOrDefault(E.Seven);", types: "enum E:byte{Seven=7}");
        yield return Case("enum_zero", "E? value=null;return (int)value.GetValueOrDefault()+7;", types: "enum E{Seven=7}");
        yield return Case("copy_struct", "N? value=null;N result=value.GetValueOrDefault(new N(){Value=7});return result.Value;", types: "struct N{public int Value;}");
        yield return Case("default_ignores_constructor", "N? value=null;return value.GetValueOrDefault().Value+7;", types: "struct N{public int Value;public N(){Value=1000;}}");
        yield return Case("tuple", "(int,int)? value=null;var result=value.GetValueOrDefault((3,4));return result.Item1+result.Item2;");
        yield return Case("tuple_defaults", "(int,bool)? value=null;var result=value.GetValueOrDefault();return !result.Item2?result.Item1+7:0;");
        yield return Case("generic_default", "return Read<int>(null)+7;", "static T Read<T>(T? value)where T:unmanaged=>value.GetValueOrDefault();");
        yield return Case("generic_fallback", "return Read<int>(null,7);", "static T Read<T>(T? value,T fallback)where T:struct=>value.GetValueOrDefault(fallback);");
        yield return Case("generic_owner", "Box<int> box=new(){Value=7};return box.Read();", types: "struct Box<T>where T:unmanaged{public T? Value;public T Read()=>Value.GetValueOrDefault();}");
        yield return Case("lambda", "Func<int?,int> read=static value=>value.GetValueOrDefault(7);return read(null);");
        yield return Case("local", "static int Read(int? value)=>value.GetValueOrDefault(7);return Read(null);");
        yield return Case("in_copy", "int? value=7;return Read(in value);", "static int Read(in int? value)=>value.GetValueOrDefault();");
        yield return Case("ref_copy", "int? value=7;return Read(ref value);", "static int Read(ref int? value)=>value.GetValueOrDefault();");
        yield return Case("fallback_eager", "int? value=7;int calls=0;int result=value.GetValueOrDefault(Count(ref calls));return calls==1?result:0;", "static int Count(ref int calls){calls++;return 0;}");
        yield return Case("out_initialized", "int? value=7;int output;int result=value.GetValueOrDefault(Count(out output));return result==7?output:0;", "static int Count(out int output){output=7;return 0;}");
        yield return Case("receiver_once", "int calls=0;int result=Make(ref calls).GetValueOrDefault();return calls==1?result:0;", "static int? Make(ref int calls){calls++;return 7;}");
        yield return Case("receiver_then_argument", "int trace=0;int result=Make(ref trace).GetValueOrDefault(Fallback(ref trace));return trace==12?result:0;", "static int? Make(ref int trace){trace=trace*10+1;return 7;}static int Fallback(ref int trace){trace=trace*10+2;return 0;}");
        yield return Case("field", "Holder value=new(){Value=7};return value.Value.GetValueOrDefault();", types: "class Holder{public int? Value;}", allocations: 1);
        yield return Case("array_element", "int?[] values={null};int index=0;int result=values[index++].GetValueOrDefault(7);return index==1?result:0;", allocations: 1);
        yield return Case("ref_return", "int? value=7;int calls=0;int result=Slot(ref value,ref calls).GetValueOrDefault();return calls==1?result:0;", "static ref int? Slot(ref int? value,ref int calls){calls++;return ref value;}");
        yield return Case("local_after_mutation", "int? value=0;return value.GetValueOrDefault(Change(ref value));", "static int Change(ref int? value){value=7;return 0;}");
        yield return Case("ref_return_after_mutation", "int? value=0;ref int? current=ref Slot(ref value);return current.GetValueOrDefault(Change(ref current));", "static ref int? Slot(ref int? value)=>ref value;static int Change(ref int? value){value=7;return 0;}");
        yield return Case("readonly_property_snapshot", "Holder value=new(7);return value.Value.GetValueOrDefault(Change(ref value));", "static int Change(ref Holder value){value=new(0);return 0;}", "readonly record struct Holder(int? Value);");
        yield return Case("implicit_fallback", "int? value=null;return value.GetValueOrDefault(new N());", types: "struct N{public static implicit operator int(N value)=>7;}");
        yield return Case("generic_conversion", "int? value=null;return Read(value,new N());", "static int Read<T>(int? value,T fallback)where T:I<T> =>value.GetValueOrDefault(fallback);", "interface I<T>where T:I<T>{static abstract implicit operator int(T value);}struct N:I<N>{public static implicit operator int(N value)=>7;}");
        yield return Case("owned_present_eager_cleanup", "N? value=new N(){Child=new Leaf(){Value=7}};N result=value.GetValueOrDefault(new N(){Child=new Leaf(){Value=0}});return result.Child.Value;", types: "struct N{public Leaf Child;}", allocations: 2);
        yield return Case("owned_missing", "N? value=null;N result=value.GetValueOrDefault(new N(){Child=new Leaf(){Value=7}});return result.Child.Value;", types: "struct N{public Leaf Child;}", allocations: 1);
        yield return Case("owned_default", "N? value=null;N result=value.GetValueOrDefault();return result.Child is null?7:0;", types: "struct N{public Leaf? Child;}");
        yield return Case("owned_present_default", "N? value=new N(){Child=new Leaf(){Value=7}};N result=value.GetValueOrDefault();return ((Leaf)result.Child).Value;", types: "struct N{public Leaf? Child;}", allocations: 1);
        yield return Case("owned_struct_generic", "N? value=null;N result=Read(value,new N(){Child=new Leaf(){Value=7}});return result.Child.Value;", "static T Read<T>(T? value,T fallback)where T:struct=>value.GetValueOrDefault(fallback);", "struct N{public Leaf Child;}", 1);
        yield return Case("unused_owned_result", "N? value=new N(){Child=new Leaf(){Value=7}};value.GetValueOrDefault(new N(){Child=new Leaf(){Value=0}});return 7;", types: "struct N{public Leaf Child;}", allocations: 2);
        yield return Case("conditional_access_present", "Holder? value=new Holder(){Value=7};return value?.Value.GetValueOrDefault()??0;", types: "class Holder{public int? Value;}", allocations: 1);
        yield return Case("user_member_same_name", "N value=new();return value.GetValueOrDefault();", types: "struct N{public int GetValueOrDefault()=>7;}");
        yield return Case("field_after_mutation", "Holder value=new(){Value=0};return value.Value.GetValueOrDefault(Change(ref value.Value));", "static int Change(ref int? value){value=7;return 0;}", "class Holder{public int? Value;}", 1);
        yield return Case("conditional_access_empty", "Holder? value=null;int calls=0;int? result=value?.Value.GetValueOrDefault(Count(ref calls));return result is null&&calls==0?7:0;", "static int Count(ref int calls){calls++;return 0;}", "class Holder{public int? Value;}");
        yield return Case("extension_nonnullable", "int value=0;return value.GetValueOrDefault();", types: "static class Extensions{public static int GetValueOrDefault(this int value)=>7;}");
        yield return Case("extension_nullable_reference", "string? value=null;return value.GetValueOrDefault();", types: "static class Extensions{public static int GetValueOrDefault(this string? value)=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Defaults_evaluation_and_resources_match_csharp(string name, string source, int allocations)
    {
        _ = name;
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("int? value=null;return value.GetValueOrDefault(3,4);")]
    [InlineData("int? value=null;return value.GetValueOrDefault(other:7);")]
    [InlineData("int? value=null;int fallback=7;return value.GetValueOrDefault(ref fallback);")]
    [InlineData("int? value=null;return value.GetValueOrDefault<int>();")]
    [InlineData("byte? value=null;int fallback=7;return value.GetValueOrDefault(fallback);")]
    [InlineData("bool? value=null;return value.GetValueOrDefault(7)?7:0;")]
    [InlineData("int value=7;return value.GetValueOrDefault();")]
    [InlineData("int? value;return value.GetValueOrDefault();")]
    public void Invalid_shapes_types_and_initialization_are_rejected(string body)
    {
        var source = Source(body);
        var reference = CSharpCompilation.Create("InvalidDefault",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("N? value=null;N result=value.GetValueOrDefault();return 0;", "", "SHP3005")]
    [InlineData("N? value=null;N result=value.GetValueOrDefault(new N(){Child=new Leaf()});return value.HasValue?0:7;", "", "OWN2001")]
    [InlineData("return 0;", "static N Bad(in N? value,N fallback)=>value.GetValueOrDefault(fallback);", "OWN2006")]
    [InlineData("return 0;", "static N Bad(ref N? value,N fallback)=>value.GetValueOrDefault(fallback);", "OWN2001")]
    [InlineData("int? value=0;return Slot(ref value).GetValueOrDefault(Change(ref value));", "static ref int? Slot(ref int? value)=>ref value;static int Change(ref int? value){value=7;return 0;}", "OWN2002")]
    public void Owning_payloads_require_valid_defaults_and_legal_consumption(string body, string methods, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, "struct N{public Leaf Child;}"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    [Theory]
    [InlineData("Holder value=new();return value.Value.GetValueOrDefault(Replace(ref value));", "static int Replace(ref Holder value){value=new();return 7;}", "class Holder{public int? Value;}", "OWN2002")]
    [InlineData("int?[] values={null};return values[0].GetValueOrDefault(Replace(ref values));", "static int Replace(ref int?[] values){values=new int?[]{7};return 0;}", "", "OWN2002")]
    [InlineData("System.Collections.Generic.List<int?> values=new(1){null};return values[0].GetValueOrDefault(Grow(ref values));", "static int Grow(ref System.Collections.Generic.List<int?> values){values.Add(7);return 0;}", "", "OWN2002")]
    [InlineData("return 0;", "static T Read<T>(T? value)where T:struct=>value.GetValueOrDefault();", "", "SHP3005")]
    [InlineData("N?[] values={null};N result=values[0].GetValueOrDefault(new N(){Child=new Leaf()});return 0;", "", "struct N{public Leaf Child;}", "SHP3014")]
    public void Receiver_storage_and_generic_defaults_remain_protected(string body, string methods, string types, string code)
    {
        var compilation = FrontendTests.Compile(Source(body, methods, types));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
    }

    public static IEnumerable<object[]> Native() => Values().Where(row => (string)row[0] is
        "fallback_eager" or "local_after_mutation" or "ref_return_after_mutation" or "owned_present_eager_cleanup" or "owned_missing" or "generic_default")
        .SelectMany(row => new[] { false, true }.Select(optimize => new object[] { row[0], row[1], optimize }));

    [WindowsTheory] [MemberData(nameof(Native))]
    public async Task Native_defaults_preserve_call_order_and_cleanup(string name, string source, bool optimize)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(5))).ExitCode);
    }

    [Theory]
    [InlineData("int? value=0;return value.GetValueOrDefault(Change(ref value));", "static int Change(ref int? value){value=7;return 0;}", 7)]
    [InlineData("int? value=0;return value.GetValueOrDefault(Change(ref value));", "static int Change(ref int? value){value=null;return 7;}", 7)]
    [InlineData("int? value=7;return (value).GetValueOrDefault(Change(ref value));", "static int Change(ref int? value){value=null;return 3;}", 3)]
    [InlineData("int? value;return value.GetValueOrDefault(Set(out value));", "static int Set(out int? value){value=7;return 0;}", null)]
    public void Reference_receiver_and_argument_order(string body, string methods, int? expected)
    {
        var source = Source(body, methods);
        var compilation = FrontendTests.Compile(source);
        if (expected is { } result)
        {
            Assert.Equal(result, CSharpDifferentialTests.ExecuteCSharp(source));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Equal(result, compilation.Interpret());
            compilation.EmitLlvm();
        }
        else
        {
            var reference = CSharpCompilation.Create("NullableReference",
                [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))],
                [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            Assert.Contains(reference.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0165");
            Assert.False(compilation.Success);
            Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "SHP2001");
        }
    }
}
