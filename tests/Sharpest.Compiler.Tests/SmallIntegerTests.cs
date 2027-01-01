using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SmallIntegerTests
{
    private static readonly MetadataReference Reference = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
    private static readonly string[] Integers = ["sbyte", "byte", "short", "ushort", "char", "int"];
    private static readonly int[] Samples = [-37, 201, -12345, 60001, 60001, -70001];
    private static string Source(string body, string members = "", string types = "") =>
        "using System;using System.Collections.Generic;" + types + "static class Program{static int Main(){" + body + "}" + members + "}";

    private static Compilation Compile(string source)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        return compilation;
    }

    private static bool CSharpAccepts(string source) => !CSharpCompilation.Create("SmallIntegerReference",
        [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))], [Reference],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);

    public static IEnumerable<object[]> Conversions()
    {
        for (int i = 0; i < Integers.Length; i++)
            foreach (var target in Integers) yield return [Integers[i], target, Samples[i]];
    }

    [Theory] [MemberData(nameof(Conversions))]
    public void Implicit_conversion_matrix_matches_fixed_csharp(string from, string to, int sample)
    {
        var source = Source($"{from} input=({from})({sample});{to} result=input;return result;");
        var compilation = FrontendTests.Compile(source);
        Assert.Equal(CSharpAccepts(source), compilation.Success);
        if (!compilation.Success) return;
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory] [MemberData(nameof(Conversions))]
    public void Unchecked_runtime_cast_matrix_preserves_signed_values(string from, string to, int sample)
    {
        var source = Source($"{from} input=({from})({sample});{to} result=unchecked(({to})input);return result;");
        var compilation = Compile(source);
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("sbyte", -129)] [InlineData("sbyte", -128)] [InlineData("sbyte", 127)] [InlineData("sbyte", 128)]
    [InlineData("short", -32769)] [InlineData("short", -32768)] [InlineData("short", 32767)] [InlineData("short", 32768)]
    [InlineData("ushort", -1)] [InlineData("ushort", 0)] [InlineData("ushort", 65535)] [InlineData("ushort", 65536)]
    public void Constant_boundaries_match_csharp(string type, int value)
    {
        foreach (var qualifier in new[] { "", "const " })
        {
            var source = Source($"{qualifier}{type} value={value};return value;");
            var compilation = FrontendTests.Compile(source);
            Assert.Equal(CSharpAccepts(source), compilation.Success);
            if (compilation.Success) Assert.Equal(value, compilation.Interpret());
        }
    }

    private static object[] Case(string name, string body, string members = "", string types = "") =>
        [name, Source(body, members, types)];

    public static IEnumerable<object[]> Values()
    {
        yield return Case("limits", "return sbyte.MinValue+sbyte.MaxValue+short.MinValue+short.MaxValue+ushort.MinValue+ushort.MaxValue;");
        yield return Case("defaults", "sbyte a=default;short b=default(short);ushort c=new ushort();return a+b+c;");
        yield return Case("signed_remainders", "sbyte a=-37;short b=-12345;ushort c=60001;return a%31+b%31+c%31;");
        yield return Case("signed_arithmetic", "sbyte a=-37;short b=-12345;ushort c=60001;return a*b+c+(a>>2)+(b>>>3);");
        yield return Case("constant_casts", "const sbyte a=unchecked((sbyte)255);const short b=unchecked((short)65535);const ushort c=unchecked((ushort)-1);return a+b+c;");
        yield return Case("updates", "sbyte a=127;short b=-32768;ushort c=65535;int old=a++;--b;c+=1;return old+a+b+c;");
        yield return Case("compound", "sbyte a=-13;short b=1000;ushort c=65530;byte n=7;a*=3;b+=n;c-=5;a>>>=2;b<<=17;c|=2;return a+b+c;");
        yield return Case("checked_valid", "int n=-128;checked{sbyte a=(sbyte)n;short b=(short)(n*2);ushort c=(ushort)(-n);a+=1;return a+b+c;}");
        yield return Case("nullable", "sbyte? a=-37;short? b=a;ushort? c=60001;int? sum=b+c;return sum.GetValueOrDefault();");
        yield return Case("nullable_updates", "short? a=32767;ushort? b=65535;sbyte? c=null;a++;b+=1;c-=2;return a.GetValueOrDefault()+b.GetValueOrDefault()+(c.HasValue?1:0);");
        yield return Case("nullable_pattern", "sbyte? value=-1;return value switch{null=>0, <0=>7, >=0=>1};");
        yield return Case("pattern_domains", "sbyte a=-128;ushort b=65535;return a switch{<0=>b switch{<=32767=>0, >32767=>7}, >=0=>1};");
        yield return Case("and_pattern", "short a=-12345;return a is >=-32768 and <0?7:0;");
        yield return Case("member_constant", "const short a=Limits.Min;const ushort b=Limits.Max;return a+b;", types:"struct Limits{public const short Min=short.MinValue;public const ushort Max=ushort.MaxValue;}");
        yield return Case("optional_parameters", "return Read()+Read(12);", "static int Read(sbyte a=-37,short b=-12345,ushort c=60001)=>a+b+c;");
        yield return Case("overload_signed", "return Pick(7);", "static int Pick(sbyte value)=>7;static int Pick(byte value)=>1;");
        yield return Case("overload_short", "return Pick(7);", "static int Pick(short value)=>7;static int Pick(ushort value)=>1;");
        yield return Case("overload_exact", "ushort n=7;return Pick(n);", "static int Pick(short value)=>1;static int Pick(ushort value)=>7;static int Pick(int value)=>2;");
        yield return Case("generic", "sbyte a=Echo((sbyte)-37);short b=Make<short>();ushort c=Echo((ushort)60001);return a+b+c;", "static T Echo<T>(T value)where T:unmanaged=>value;static T Make<T>()where T:struct=>new T();");
        yield return Case("references", "sbyte a=-37;short b;ushort c=60001;Set(ref a,out b,in c);return a+b+c;", "static void Set(ref sbyte a,out short b,in ushort c){a++;b=(short)c;}");
        yield return Case("tuple", "(sbyte A,short B,ushort C) value=(-37,-12345,60001);return value.A+value.B+value.C;");
        yield return Case("conditional", "bool flag=true;sbyte a=-37;short b=-12345;var value=flag?a:b;return value;");
        yield return Case("conditional_constant", "const short a=true?(sbyte)-37:(short)-12345;return a;");
        yield return Case("conditional_constant_conversion", "const ushort a=true?(sbyte)1:2;return a;");
        yield return Case("conditional_int_constant", "return Pick(true?(byte)1:2);", "static int Pick(byte n)=>1;static int Pick(int n)=>7;");
        yield return Case("enum_conversion", "sbyte zero=0;E a=(E)zero;short n=-37;E b=(E)n;return (short)b+(int)a;", types:"enum E{Zero=0}");
        yield return Case("enum_constants", "return (int)E.Value;", types:"enum E{First=(short)-37,Value=First+(sbyte)7}");
        yield return Case("record_hash", "Small value=new(-37,-12345,60001);return value.GetHashCode();", types:"readonly record struct Small(sbyte A,short B,ushort C);");
        yield return Case("switch_result", "sbyte a=-37;short b=-12345;var value=1 switch{1=>a,_=>b};return value;");
        yield return Case("collection_spread", "byte[] a=[201];short[] b=[..a];char[] c=[(char)60001];ushort[] d=[..c];return b[0]+d[0];");
        yield return Case("static_view", "ReadOnlySpan<short> a=[-32768,32767];ReadOnlySpan<sbyte> b=[-128,127];ReadOnlySpan<ushort> c=[0,65535];return a[0]+a[1]+b[0]+b[1]+c[1];");
        yield return Case("span_search", "Span<short> values=stackalloc short[]{-37,0,123};ReadOnlySpan<short> other=stackalloc short[]{-37,0,123};return values.SequenceEqual(other)&&values.IndexOf((short)-37)==0&&values.IndexOfAny((short)0,(short)123)==1?7:0;");
        yield return Case("list_search", "List<sbyte> a=new(){-128,0,127};List<ushort> b=new(){0,60001};return a.Contains(-128)&&a.IndexOf(127)==2&&b.Contains(60001)?7:0;");
        yield return Case("interpolation", "sbyte a=-37;short b=-12345;ushort c=60001;string value=$\"{a},{b},{c}\";return value==\"-37,-12345,60001\"?7:0;");
        yield return Case("record", "Small a=new(-37,-12345,60001);Small b=new(-37,-12345,60001);return a==b&&a.GetHashCode()==b.GetHashCode()?7:0;", types:"readonly record struct Small(sbyte A,short B,ushort C);");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Existing_scalar_features_compose_with_small_integers(string name, string source)
    {
        _ = name;
        var expected = CSharpDifferentialTests.ExecuteCSharp(source);
        var compilation = Compile(source);
        Assert.Equal(expected, compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory]
    [InlineData("sbyte a=-1;byte b=a;")] [InlineData("short a=-1;ushort b=a;")]
    [InlineData("ushort a=1;short b=a;")] [InlineData("const short a=1;sbyte b=a;")]
    [InlineData("short a=1;int n=1;a+=n;")] [InlineData("sbyte a=1;a+=128;")]
    [InlineData("short a=(short)32768;")] [InlineData("ushort a=(ushort)-1;")]
    [InlineData("sbyte a=(sbyte)-129;")] [InlineData("short a=1;ref int b=ref a;")]
    [InlineData("sbyte a=1;char b=a;")] [InlineData("short? a=1;int n=1;a+=n;")]
    public void Invalid_conversions_and_aliases_are_rejected(string body)
    {
        var source = Source(body + "return 0;");
        Assert.False(CSharpAccepts(source));
        Assert.False(FrontendTests.Compile(source).Success);
    }

    public static IEnumerable<object[]> Overflows()
    {
        yield return ["int n=-129;return checked((sbyte)n);"];
        yield return ["int n=128;return checked((sbyte)n);"];
        yield return ["int n=-32769;return checked((short)n);"];
        yield return ["int n=32768;return checked((short)n);"];
        yield return ["int n=-1;return checked((ushort)n);"];
        yield return ["int n=65536;return checked((ushort)n);"];
        yield return ["sbyte n=127;checked{n++;}return n;"];
        yield return ["short n=-32768;checked{n-=1;}return n;"];
        yield return ["ushort? n=65535;checked{n++;}return n.Value;"];
    }

    [Theory] [MemberData(nameof(Overflows))]
    public void Checked_overflows_panic_instead_of_truncating(string body)
    {
        var source = Source(body);
        var error = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<OverflowException>(error.InnerException);
        var compilation = Compile(source);
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory] [InlineData("sbyte", "-128", 2)] [InlineData("short", "-32768", 4)] [InlineData("ushort", "65535", 4)]
    public void Options_preserve_full_payload_domain_without_integer_niches(string keyword, string value, int bytes)
    {
        var source = "using Sharpest;" + Source($"var item=Option<{keyword}>.Some(({keyword})({value}));return item.Unwrap();");
        var compilation = Compile(source);
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source, VariantCases.CSharpAdapter), compilation.Interpret());
        var variant = compilation.Lir!.LayoutTypes.OfType<VariantTypeSymbol>().Single();
        Assert.Equal(bytes, TargetLayout.Get(variant).Size);
        Assert.Null(TargetLayout.GetVariant(variant).Niche);
        compilation.EmitLlvm();
    }

    [Theory] [InlineData("sbyte", 1)] [InlineData("short", 2)] [InlineData("ushort", 2)]
    public void Native_layout_and_accounted_array_storage_are_compact(string keyword, int size)
    {
        var type = keyword == "sbyte" ? TypeSymbol.SByte : keyword == "short" ? TypeSymbol.Short : TypeSymbol.UShort;
        Assert.Equal(size, TargetLayout.Get(type).Size);
        Assert.Equal(size, TargetLayout.Get(type).Alignment);
        Assert.Null(TargetLayout.Get(type).Niche);
        var compilation = Compile(Source($"{keyword}[] values=new {keyword}[3];return values.Length;"));
        var result = compilation.InterpretWithResources();
        Assert.Equal(3, result.ExitCode);
        Assert.Equal(size * 3, result.TotalAllocatedPayloadBytes);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
        compilation.EmitLlvm();
    }

    [Fact]
    public void Generated_code_sign_extends_only_signed_integers()
    {
        var ir = Compile(Source("return Signed8(-1)+Signed16(-1)+Unsigned16(65535);",
            "static int Signed8(sbyte n)=>n;static int Signed16(short n)=>n;static int Unsigned16(ushort n)=>n;")).EmitLlvm();
        Assert.Contains("sext i8 ", ir);
        Assert.Contains("sext i16 ", ir);
        Assert.Contains("zext i16 ", ir);
    }

    [Theory] [InlineData("sbyte", false)] [InlineData("short", false)] [InlineData("ushort", true)]
    public void Remainder_selection_preserves_the_signed_domain(string keyword, bool unsigned)
    {
        var compilation = Compilation.CreateLibrary(new SourceFile("small-remainder.sp",
            $"public static class Api{{public static int Read(int n)=>({keyword})n%31;}}"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var ir = compilation.EmitLibraryLlvm([new("read", "Api.Read")]);
        Assert.Contains(unsigned ? "urem i32" : "srem i32", ir);
        Assert.DoesNotContain(unsigned ? "srem i32" : "urem i32", ir);
    }

    [Theory] [InlineData("sbyte")] [InlineData("short")] [InlineData("ushort")]
    public void New_internal_types_do_not_expand_the_c_export_abi(string keyword)
    {
        foreach (var parameter in new[] { keyword, $"ReadOnlySpan<{keyword}>" })
        {
            var compilation = Compilation.CreateLibrary(new SourceFile("small-export.sp",
                $"using System;public static class Api{{public static int Read({parameter} n)=>0;}}"));
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            Assert.Throws<ArgumentException>(() => compilation.EmitLibraryLlvm([new("read", "Api.Read")]));
        }
    }

    [WindowsTheory]
    [InlineData(false, 0)] [InlineData(true, 70)]
    public async Task Native_smoke_preserves_values_storage_and_checked_bounds(bool overflow, int expected)
    {
        var source = overflow ? Source("int n=-129;return checked((sbyte)n);")
            : Source("short[] a=[-32768,32767];sbyte x=-37;ushort y=60001;short? n=a[0];n++;string text=$\"{x},{n.Value},{y}\";" +
                "ReadOnlySpan<short> view=[-32768,32767];return text==\"-37,-32767,60001\"&&a[0]==view[0]&&Read(x,y)==59964&&x%31==-6?0:1;",
                "static int Read(sbyte a,ushort b)=>a+b;");
        var compilation = Compile(source);
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "small-integers.exe"), optimize: true);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(built.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
