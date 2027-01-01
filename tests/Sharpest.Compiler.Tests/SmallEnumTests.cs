using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SmallEnumTests
{
    private static readonly MetadataReference Reference = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
    public static IEnumerable<object[]> Types()
    {
        yield return ["sbyte", -128, 127, 1];
        yield return ["short", -32768, 32767, 2];
        yield return ["ushort", 0, 65535, 2];
    }

    private static string Source(string keyword, int minimum, int maximum, string body, string members = "", string declarations = "") =>
        "using System;using System.Collections.Generic;" +
        $"enum E:{keyword}{{Min={minimum},Zero=0,One=1,Max={maximum},Alias=One,AfterMin=Min+1}}" +
        $"enum Other:{keyword}{{One=1}}" +
        "struct Mixed{public byte First;public E Value;public byte Last;}" + declarations +
        "static class Program{static int Main(){" + body + "}" + members + "}";

    private static Compilation Compile(string source)
    {
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        return compilation;
    }

    private static bool CSharpAccepts(string source) => !CSharpCompilation.Create("SmallEnumReference",
        [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp12))], [Reference],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error);

    public static IEnumerable<object[]> Values()
    {
        foreach (var type in Types())
        {
            var keyword = (string)type[0]; var minimum = (int)type[1]; var maximum = (int)type[2];
            object[] Case(string name, string body, string members = "", string declarations = "") =>
                [keyword + "_" + name, Source(keyword, minimum, maximum, body, members, declarations)];
            yield return Case("members_defaults", "E a=default;E b=new E();return (int)a+(int)b+(int)E.AfterMin+(int)E.Alias;");
            yield return Case("wrap_addition", "E a=E.Max;E b=a+1;E c=1+a;return (int)b+(int)c;");
            yield return Case("wrap_subtraction", "E a=E.Min;E b=a-1;return (int)b;");
            yield return Case("reversed_subtraction", $"E a=E.Min;{keyword} n=({keyword})2;E result=n-a;return (int)result;");
            yield return Case("difference_type", "E a=E.One;E b=E.Zero;return Pick(a-b);",
                $"static int Pick({keyword} n)=>7;static int Pick(int n)=>0;");
            yield return Case("difference_wrap", "E a=E.Min;E b=E.Max;return a-b;");
            yield return Case("constant_wrap", "const E a=unchecked(E.Max+1);const E b=unchecked(E.Min-1);return (int)a+(int)b;");
            yield return Case("constant_complement", "const E a=~E.Min;const E b=~E.Max;E c=E.Min;return a==~c?(int)a+(int)b:0;");
            yield return Case("constant_difference", $"const {keyword} n=unchecked(E.Min-E.Max);return n;");
            yield return Case("bitwise", "E a=(E)5;E b=(E)3;return (int)(a&b)+(int)(a|b)+(int)(a^b)+(int)~a;");
            yield return Case("ordered", "E a=E.Min;E b=E.Max;return a<b&&a<=b&&b>a&&b>=a&&a!=b?7:0;");
            yield return Case("zero", "E a=(sbyte)0;E b=(short)0;E c=(ushort)0;return a==b&&b==c&&a==0?7:0;");
            yield return Case("updates", "E a=E.Max;E old=a++;E current=++a;--a;a--;return (int)old+(int)current+(int)a;");
            yield return Case("compound", "E a=E.Max;a+=1;a-=1;a|=(E)3;a&=(E)15;a^=(E)1;return (int)a;");
            yield return Case("compound_difference", "E a=E.Min;a-=E.Max;return (int)a;");
            yield return Case("checked_valid", $"int n={minimum};E value=checked((E)n);checked{{value++;value+=1;}}return (int)value;");
            yield return Case("enum_cast", "E a=E.Min;Other b=(Other)a;return (int)b;");
            yield return Case("nullable", "E? a=E.Max;E? old=a++;a-=1;E? b=a+1;return (int)old.Value+(int)b.Value;");
            yield return Case("nullable_empty", "E? a=null;a++;a+=1;return a.HasValue?0:7;");
            yield return Case("nullable_compare", "E? a=E.Min;E? b=E.Max;return a<b&&~a==~E.Min?7:0;");
            yield return Case("references", "E a;Set(out a);ref E alias=ref a;alias++;return Read(in a);",
                "static void Set(out E n){n=E.Min;}static int Read(in E n)=>(int)n;");
            yield return Case("generic", "E a=Keep(E.Min);E b=Make<E>();return (int)a+(int)b;",
                "static T Keep<T>(T value)where T:unmanaged=>value;static T Make<T>()where T:unmanaged=>new T();");
            yield return Case("optional", "return Read()+Read(E.Max);", "static int Read(E value=E.Min)=>(int)value;");
            yield return Case("record_hash", "Tag a=new(E.Min);Tag b=new(E.Min);return a==b?a.GetHashCode():0;", declarations:"readonly record struct Tag(E Value);");
            yield return Case("array_list_span", "E[] values=[E.Min,E.Max];Span<E> view=values;view[0]++;List<E> list=new(){view[0],view[1]};int sum=0;foreach(var n in list)sum+=(int)n;return sum;");
            yield return Case("static_view", "ReadOnlySpan<E> values=[E.Min,(E)2,E.Max];return (int)values[0]+(int)values[1]+(int)values[2];");
            yield return Case("switch_unnamed", "E value=(E)2;return value switch{E.Min=>0,E.One=>1,_=>7};");
            yield return Case("relational_switch", "E value=E.Min;return value switch{<E.One=>7,>=E.One=>0};");
            yield return Case("relational_is", "E value=E.Max;return value is >E.Zero and <=E.Max?7:0;");
            yield return Case("nullable_relational", "E? value=E.Min;return value switch{null=>0,<E.One=>7,>=E.One=>1};");
            yield return Case("switch_minimum", "E value=E.Min;return value switch{E.Min=>7,_=>0};");
            yield return Case("switch_goto", "E value=E.Max;switch(value){case E.Max:goto case E.Min;case E.Min:return 7;default:return 0;}");
            yield return Case("initializer_forward", "return (int)Forward.First+(int)Forward.Next;",
                declarations:$"enum Forward:{keyword}{{First=Last,Next,Last={minimum}}}");
        }
    }

    [Theory] [MemberData(nameof(Values))]
    public void Values_and_result_types_match_fixed_csharp(string name, string source)
    {
        _ = name;
        var expected = CSharpDifferentialTests.ExecuteCSharp(source);
        var compilation = Compile(source);
        Assert.Equal(expected, compilation.Interpret());
        compilation.EmitLlvm();
    }

    public static IEnumerable<object[]> Offsets()
    {
        foreach (var underlying in new[] { "int", "byte", "sbyte", "short", "ushort" })
            foreach (var numeric in new[] { "int", "byte", "sbyte", "short", "ushort", "char" })
                yield return [underlying, numeric];
    }

    [Theory] [MemberData(nameof(Offsets))]
    public void Offset_implicit_conversions_match_csharp(string underlying, string numeric)
    {
        var source = Source(underlying, 0, 7, $"E value=E.One;{numeric} n=({numeric})2;value+=n;return (int)(value+n)+(int)(n+value);");
        var compilation = FrontendTests.Compile(source);
        Assert.Equal(CSharpAccepts(source), compilation.Success);
        if (!compilation.Success) return;
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory] [MemberData(nameof(Offsets))]
    public void Constant_zero_subtraction_chooses_the_same_result_type_as_csharp(string underlying, string numeric)
    {
        var source = Source(underlying, 0, 7,
            $"E value=E.One;return Pick(({numeric})0-value)*10+Pick(value-({numeric})0);",
            $"static int Pick(E n)=>1;static int Pick({underlying} n)=>2;");
        var compilation = FrontendTests.Compile(source);
        Assert.Equal(CSharpAccepts(source), compilation.Success);
        if (!compilation.Success) return;
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory] [MemberData(nameof(Types))]
    public void Invalid_initializers_and_numeric_operations_are_rejected(string keyword, int minimum, int maximum, int size)
    {
        _ = size;
        foreach (var initializer in new[] { (minimum - 1).ToString(), (maximum + 1).ToString(), $"({keyword})({minimum - 1})" })
        {
            var source = Source(keyword, minimum, maximum, "return 0;", declarations:$"enum Bad:{keyword}{{Value={initializer}}}");
            Assert.False(CSharpAccepts(source));
            Assert.Contains(FrontendTests.Compile(source).Diagnostics, d => d.Code == "SHP3027");
        }
        foreach (var body in new[]
        {
            "E a=E.Max+1;", "E a=E.Min-1;", $"const {keyword} n=E.Min-E.Max;",
            "E a=E.One;int n=1;a+=n;", "E a=E.One;Other b=a;", "E a=(char)0;",
            "E a=E.One;return (int)(a*2);", "E a=E.One;return (int)(a/2);",
            "E a=E.One;ref int n=ref a;", "E a=E.One;return a switch{>Other.One=>7,_=>0};"
        })
        {
            var source = Source(keyword, minimum, maximum, body + "return 0;");
            Assert.False(CSharpAccepts(source), source);
            Assert.False(FrontendTests.Compile(source).Success, source);
        }
    }

    [Theory] [MemberData(nameof(Types))]
    public void Auto_increment_and_non_exhaustive_patterns_use_the_full_domain(string keyword, int minimum, int maximum, int size)
    {
        _ = size;
        var overflow = Source(keyword, minimum, maximum, "return 0;", declarations:$"enum Bad:{keyword}{{Last={maximum},Overflow}}");
        Assert.False(CSharpAccepts(overflow));
        Assert.Contains(FrontendTests.Compile(overflow).Diagnostics, d => d.Code == "SHP3027");
        var incomplete = Source(keyword, minimum, maximum, "E value=(E)2;return value switch{E.Min=>0,E.One=>2,E.Max=>3};");
        Assert.Contains(FrontendTests.Compile(incomplete).Diagnostics, d => d.Code == "SHP3021");
        var duplicate = Source(keyword, minimum, maximum, "E value=E.One;switch(value){case E.One:return 1;case E.Alias:return 2;default:return 0;}");
        Assert.False(CSharpAccepts(duplicate));
        Assert.Contains(FrontendTests.Compile(duplicate).Diagnostics, d => d.Code == "SHP3022");
    }

    [Theory] [InlineData("int")] [InlineData("byte")] [InlineData("sbyte")] [InlineData("short")] [InlineData("ushort")]
    public void Relational_patterns_cover_the_open_underlying_domain(string keyword)
    {
        var source = Source(keyword, 0, 7, "E value=(E)3;return value switch{<E.One=>0,>=E.One=>7};");
        var compilation = Compile(source);
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source), compilation.Interpret());
        compilation.EmitLlvm();
    }

    [Theory] [MemberData(nameof(Types))]
    public void Compact_layout_keeps_all_bit_patterns_available(string keyword, int minimum, int maximum, int size)
    {
        var compilation = Compile(Source(keyword, minimum, maximum, "E[] values=new E[3];values[1]=E.Min;return values.Length;"));
        var mixed = compilation.Hir!.Types.Single(t => t.Name == "Mixed");
        var type = Assert.IsType<EnumTypeSymbol>(mixed.Fields[1].Type);
        Assert.Equal(keyword, type.UnderlyingType.Name);
        Assert.Equal(size, TargetLayout.Get(type).Size);
        Assert.Equal(size, TargetLayout.Get(type).Alignment);
        Assert.Null(TargetLayout.Get(type).Niche);
        Assert.Equal(new[] { 0, size, size * 2 }, TargetLayout.Get(mixed).Fields.Select(f => f.Offset));
        Assert.Equal(size == 1 ? 3 : 6, TargetLayout.Get(mixed).Size);
        var result = compilation.InterpretWithResources();
        Assert.Equal(size * 3, result.TotalAllocatedPayloadBytes);
        Assert.Equal(1, result.AllocationCount);
        Assert.Equal(1, result.DropCount);
    }

    [Theory] [MemberData(nameof(Types))]
    public void Option_payloads_and_unnamed_values_keep_explicit_tags(string keyword, int minimum, int maximum, int size)
    {
        var source = "using Sharpest;" + Source(keyword, minimum, maximum,
            "var item=Option<E>.Some((E)2);return item switch{{IsSome:true,Value:E.One}=>0,{IsSome:true,Value:var n}=>(int)n,_=>1};");
        var compilation = Compile(source);
        Assert.Equal(CSharpDifferentialTests.ExecuteCSharp(source, VariantPatternCases.Adapter), compilation.Interpret());
        var variant = compilation.Lir!.LayoutTypes.OfType<VariantTypeSymbol>().Single();
        Assert.Equal(size * 2, TargetLayout.Get(variant).Size);
        Assert.Null(TargetLayout.GetVariant(variant).Niche);
        compilation.EmitLlvm();
    }

    [Theory] [MemberData(nameof(Types))]
    public void Checked_casts_updates_and_differences_fail_before_truncation(string keyword, int minimum, int maximum, int size)
    {
        _ = size;
        foreach (var body in new[]
        {
            $"int n={minimum - 1};return (int)checked((E)n);",
            $"int n={maximum + 1};return (int)checked((E)n);",
            "E value=E.Max;checked{value++;}return (int)value;",
            "E value=E.Min;checked{value-=1;}return (int)value;",
            "E first=E.Min;E second=E.Max;return checked(first-second);",
            "E? value=E.Max;checked{value+=1;}return (int)value.Value;"
        })
        {
            var source = Source(keyword, minimum, maximum, body);
            var error = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
            Assert.IsType<OverflowException>(error.InnerException);
            var compilation = Compile(source);
            Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
            compilation.EmitLlvm();
        }
    }

    [WindowsTheory] [InlineData(false, 0)] [InlineData(true, 70)]
    public async Task Native_smoke_keeps_signed_storage_and_checked_enum_bounds(bool overflow, int expected)
    {
        var source = overflow
            ? Source("short", -32768, 32767, "E value=E.Min;checked{value-=1;}return (int)value;")
            : Source("sbyte", -128, 127,
                "E value=E.Max;value++;short offset=7;Wide wide=Wide.Min;wide+=offset;" +
                "char code=(char)60001;Unsigned result=Unsigned.Zero+code;" +
                "E[] values=[value,~value];ReadOnlySpan<Wide> view=[Wide.Min,Wide.Max];" +
                "return (int)values[0]==-128&&(int)values[1]==127&&(int)wide==-32761&&(int)result==60001&&(int)view[0]==-32768?0:1;",
                declarations:"enum Wide:short{Min=-32768,Max=32767}enum Unsigned:ushort{Zero=0}");
        var compilation = Compile(source);
        using var directory = new TestDirectory();
        var built = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "small-enums.exe"), optimize:true);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(built.ExecutablePath, [], timeout:TimeSpan.FromSeconds(10))).ExitCode);
    }
}
