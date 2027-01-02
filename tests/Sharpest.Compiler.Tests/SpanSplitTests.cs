using System.Reflection;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class SpanSplitTests
{
    private static string Source(string body, string methods = "", string types = "") =>
        "using System;" + types + "static class Program{static int Main(){" + body + "}" + methods + "}";
    private static string Characters(string value) => "[" + string.Join(",", value.Select(character => $"'\\u{(int)character:X4}'")) + "]";
    private static object[] Case(string name, string body, int allocations = 0, string methods = "", string types = "") =>
        [name, Source(body, methods, types), allocations];

    public static IEnumerable<object[]> Matrices()
    {
        foreach (var text in new[] { "", "a", ",", ",,", ",a,,b,,", " a , , b , ", "   ,\t, ", "a,b,c,d,e,f,g", "\u3000a,\u00A0b\u2000,", "a\0b\0", "\u200Ba,\uFEFFb" })
            yield return ["element:" + text, Matrix(text, "source.Split(target,',',options)")];
        foreach (var text in new[] { "", "::", "a::b::", "::a::::b::::", " a :: :: b :: ", "a:::b::::c", "::::::", "a::b::c::d::e::f" })
            yield return ["sequence:" + text, Matrix(text, "source.Split(target,[':',':'],options)")];
        yield return ["empty_sequence", Matrix(" a , b ", "source.Split(target,ReadOnlySpan<char>.Empty,options)")];
        yield return ["long_sequence", Matrix("a", "source.Split(target,['a','b','c'],options)")];
        foreach (var text in new[] { "", "a;b|c", ";;a|;b||", " a ; | b ; ", "a;b|c;d|e;f|g" })
            yield return ["any:" + text, Matrix(text, "source.SplitAny(target,[';','|'],options)")];
        foreach (var text in new[] { "", " a\t\nb\r ", "\u3000a\u00A0b\u2000", "\u200Ba\uFEFFb", "\t\n\v\f\r \u0085\u00A0\u1680\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u2028\u2029\u202F\u205F\u3000" })
            yield return ["whitespace:" + text, Matrix(text, "source.SplitAny(target,ReadOnlySpan<char>.Empty,options)")];
    }

    private static string Matrix(string text, string call) => Source($$"""
        ReadOnlySpan<char> source={{Characters(text)}};
        Span<Range> buffer=stackalloc Range[6];int hash=1;
        for(int capacity=0;capacity<=6;capacity++)
        {
            for(int flags=0;flags<4;flags++)
            {
                for(int i=0;i<buffer.Length;i++)buffer[i]=new Range(19,23);
                var target=buffer[..capacity];var options=(StringSplitOptions)flags;
                int count={{call}};hash=unchecked(hash*31+count);
                for(int i=0;i<count;i++)
                {
                    Range range=buffer[i];
                    hash=unchecked(hash*31+range.Start.Value);hash=unchecked(hash*31+range.End.Value);
                    hash=unchecked(hash*31+(range.Start.IsFromEnd?1:0)+(range.End.IsFromEnd?2:0));
                    hash=unchecked(hash*31+source[range].Length);
                }
                for(int i=count;i<buffer.Length;i++)if(!buffer[i].Equals(new Range(19,23)))return -1234567;
            }
        }
        return hash;
        """);

    [Theory] [MemberData(nameof(Matrices))]
    public void Ranges_match_csharp_for_options_capacities_and_untouched_suffixes(string name, string source)
    {
        var expected = CSharpDifferentialTests.ExecuteCSharp(source);
        Assert.NotEqual(-1234567, expected);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(expected, result.ExitCode);
        Assert.Equal(0, result.AllocationCount);
        Assert.Equal(0, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    public static IEnumerable<object[]> Values()
    {
        yield return Case("scalar_optional", "ReadOnlySpan<char> text=['a',',','7'];Span<Range> ranges=stackalloc Range[3];int count=text.Split(ranges,',');return count==2&&text[ranges[1]][0]=='7'?7:0;");
        yield return Case("any_optional", "ReadOnlySpan<char> text=['a','|','7'];Span<Range> ranges=stackalloc Range[3];return text.SplitAny(ranges,['|'])==2&&text[ranges[1]][0]=='7'?7:0;");
        yield return Case("sequence_optional", "ReadOnlySpan<char> text=['a',':',':','7'];Span<Range> ranges=stackalloc Range[3];return text.Split(ranges,[':',':'])==2&&text[ranges[1]][0]=='7'?7:0;");
        yield return Case("destination_array", "ReadOnlySpan<char> text=['a',',','7'];Range[] ranges=new Range[3];return text.Split(ranges,',')==2&&text[ranges[1]][0]=='7'?7:0;", 1);
        yield return Case("temporary_destination", "ReadOnlySpan<char> text=['a',',','7'];return text.Split(new Range[3],',')==2?7:0;", 1);
        yield return Case("unused_result_writes", "ReadOnlySpan<char> text=['a',',','7'];Span<Range> ranges=stackalloc Range[3];text.Split(ranges,',');return text[ranges[1]][0]=='7'?7:0;");
        yield return Case("offset_destination", "ReadOnlySpan<char> text=['a',',','7'];Span<Range> ranges=stackalloc Range[4];ranges[0]=new Range(9,10);ranges[3]=new Range(11,12);int count=text.Split(ranges[1..3],',');return count==2&&ranges[0].Start.Value==9&&ranges[3].Start.Value==11&&text[ranges[2]][0]=='7'?7:0;");
        yield return Case("readonly_overlap", "ReadOnlySpan<char> text=['a','|','7','|','b'];Span<Range> ranges=stackalloc Range[4];return text.Split(ranges,text[1..2])==3&&text[ranges[1]][0]=='7'?7:0;");
        yield return Case("range_result_does_not_borrow_source", "char[] owner=['a',',','7'];ReadOnlySpan<char> text=owner;Span<Range> ranges=stackalloc Range[3];int count=text.Split(ranges,',');owner=['x',',','9'];return count==2&&owner.AsSpan()[ranges[1]][0]=='9'?7:0;", 2);
        yield return Case("named_and_textual_order", "ReadOnlySpan<char> text=['a',',','7'];Span<Range> ranges=stackalloc Range[3];int trace=0;int count=Data(text,ref trace).Split(options:Options(ref trace),separator:Separator(ref trace),destination:Destination(ranges,ref trace));return count==2&&trace==1234&&text[ranges[1]][0]=='7'?7:0;",
            methods: "static ReadOnlySpan<char> Data(ReadOnlySpan<char> value,ref int trace){trace=trace*10+1;return value;}static StringSplitOptions Options(ref int trace){trace=trace*10+2;return StringSplitOptions.None;}static char Separator(ref int trace){trace=trace*10+3;return ',';}static Span<Range> Destination(Span<Range> value,ref int trace){trace=trace*10+4;return value;}");
        yield return Case("conditional_collections", "ReadOnlySpan<char> text=['a','|','7'];Span<Range> ranges=stackalloc Range[3];bool choose=true;return text.SplitAny(ranges,choose?['|']:[','])==2&&text.Split(ranges,choose?['|']:[','])==2?7:0;");
        yield return Case("switch_collections", "ReadOnlySpan<char> text=['a','|','7'];Span<Range> ranges=stackalloc Range[3];int key=1;return text.SplitAny(ranges,key switch{1=>['|'],_=>[',']})==2?7:0;");
        yield return Case("explicit_default_separator", "ReadOnlySpan<char> text=['a','\0','7'];Span<Range> ranges=stackalloc Range[3];return text.Split(ranges,default(char))==2&&text[ranges[1]][0]=='7'?7:0;");
        yield return Case("enum_zero_options", "ReadOnlySpan<char> text=['a',',','7'];Span<Range> ranges=stackalloc Range[3];return text.Split(ranges,',',0)==2?7:0;");
        yield return Case("qualified_options", "ReadOnlySpan<char> text=[' ','7',' '];Span<Range> ranges=stackalloc Range[3];return text.SplitAny(destination:ranges,separators:ReadOnlySpan<char>.Empty,options:global::System.StringSplitOptions.RemoveEmptyEntries)==1&&text[ranges[0]][0]=='7'?7:0;");
        yield return Case("options_alias", "ReadOnlySpan<char> text=[' ','7',' '];Span<Range> ranges=stackalloc Range[3];Opt options=Opt.RemoveEmptyEntries|Opt.TrimEntries;return text.Split(ranges,',',options)==1&&text[ranges[0]][0]=='7'&&text[ranges[0]].Length==1?7:0;", types: "using Opt=System.StringSplitOptions;");
        yield return Case("empty_destination_evaluates_arguments", "ReadOnlySpan<char> text=ReadOnlySpan<char>.Empty;int trace=0;return text.Split(Destination(ref trace),Separator(ref trace))==0&&trace==12?7:0;",
            methods: "static Span<Range> Destination(ref int trace){trace=trace*10+1;return Span<Range>.Empty;}static char Separator(ref int trace){trace=trace*10+2;return ',';}");
        yield return Case("saved_destination_length", "ReadOnlySpan<char> text=['a',',','7'];Range[] ranges=new Range[3];int capacity=ranges.Length;return text.Split(ranges,Separator(capacity))==2&&text[ranges[1]][0]=='7'?7:0;", 1,
            "static char Separator(int count)=>count==3?',':'|';");
        yield return Case("offset_source_ranges_are_relative", "ReadOnlySpan<char> owner=['x','a',',','7','x'];var text=owner[1..^1];Span<Range> ranges=stackalloc Range[3];return text.Split(ranges,',')==2&&ranges[1].Start.Value==2&&text[ranges[1]][0]=='7'?7:0;");
        yield return Case("reused_destination", "ReadOnlySpan<char> first=['a',',','7'],second=['b'];Span<Range> ranges=stackalloc Range[3];if(first.Split(ranges,',')!=2)return 1;Range saved=ranges[1];return second.Split(ranges,',')==1&&ranges[1].Equals(saved)&&second[ranges[0]][0]=='b'?7:0;");
        yield return Case("local_text_does_not_escape_in_ranges", "Range[] ranges=new Range[3];int count=Parse(ranges);ReadOnlySpan<char> text=['x',',','7'];return count==2&&text[ranges[1]][0]=='7'?7:0;", 2,
            "static int Parse(Span<Range> destination){char[] local=['a',',','b'];ReadOnlySpan<char> source=local;return source.Split(destination,',');}");
        yield return Case("generic_owner", "ReadOnlySpan<char> text=['a',',','7'];Span<Range> ranges=stackalloc Range[3];return Parser<int>.Count(text,ranges)==2&&text[ranges[1]][0]=='7'?7:0;", types: "static class Parser<T>{public static int Count(ReadOnlySpan<char> source,Span<Range> destination)=>source.Split(destination,',');}");
        yield return Case("unrelated_extension", "return 7.Split();", types: "static class More{public static int Split(this int value)=>value;}");
        yield return Case("user_member", "Other value=default;return value.SplitAny();", types: "struct Other{public int SplitAny()=>7;}");
    }

    [Theory] [MemberData(nameof(Values))]
    public void Calls_preserve_order_resources_and_range_value_semantics(string name, string source, int allocations)
    {
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, $"{name}: {string.Join("\n", compilation.Diagnostics)}");
        var result = compilation.InterpretWithResources();
        Assert.Equal(7, result.ExitCode);
        Assert.Equal(allocations, result.AllocationCount);
        Assert.Equal(allocations, result.DropCount);
        Assert.Equal(0, result.ReallocationCount);
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("Span<Range> ranges=Span<Range>.Empty;text.Split(ranges,',',(StringSplitOptions)4);")]
    [InlineData("Span<Range> ranges=stackalloc Range[2];text.SplitAny(ranges,ReadOnlySpan<char>.Empty,(StringSplitOptions)(-1));")]
    public void Invalid_options_are_checked_even_for_empty_sources_destinations_and_unused_results(string body)
    {
        var source = Source("ReadOnlySpan<char> text=ReadOnlySpan<char>.Empty;" + body + "return 0;");
        var error = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<ArgumentException>(error.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(() => compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("text.Split(ranges);", "SHP3045")]
    [InlineData("text.Split<int>(ranges,',');", "SHP3045")]
    [InlineData("text.Split(ranges,',',StringSplitOptions.None,0);", "SHP3045")]
    [InlineData("text.Split(buffer:ranges,separator:',');", "SHP3045")]
    [InlineData("text.SplitAny(ranges,separator:[',']);", "SHP3045")]
    [InlineData("text.Split(ranges,default);", "SHP3054")]
    [InlineData("text.Split(ranges,new());", "SHP3054")]
    [InlineData("text.Split(ranges,(byte)44);", "SHP1004")]
    [InlineData("text.Split(ranges,',',1);", "SHP1004")]
    [InlineData("ReadOnlySpan<Range> read=ranges;text.Split(read,',');", "SHP1004")]
    [InlineData("text.Split(ref ranges,',');", "SHP3045")]
    [InlineData("Span<Range> output;return text.Split(output,',');", "SHP3013")]
    public void Invalid_shapes_types_and_permissions_are_rejected(string body, string code)
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<char> text=['a',',','7'];Span<Range> ranges=stackalloc Range[3];" + body + "return 0;"));
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == code);
        Assert.Throws<InvalidOperationException>(() => compilation.EmitLlvm());
    }

    [Theory]
    [InlineData("char[] owner=['a',',','7'];ReadOnlySpan<char> text=owner;Span<Range> ranges=stackalloc Range[3];return text.Split(ranges,Replace(ref owner));", "static char Replace(ref char[] owner){owner=['x'];return ',';}")]
    [InlineData("ReadOnlySpan<char> text=['a',',','7'];Range[] ranges=new Range[3];return text.Split(ranges,Replace(ref ranges));", "static char Replace(ref Range[] ranges){ranges=new Range[3];return ',';}")]
    [InlineData("ReadOnlySpan<char> text=['a',',','7'];Range[] ranges=new Range[3];return text.Split(ranges,Separator(ranges.Length));", "static char Separator(int count)=>',';")]
    public void Source_and_destination_replacement_during_later_arguments_is_rejected(string body, string method)
    {
        var source = Source(body, method);
        var compilation = FrontendTests.Compile(source);
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Code == "OWN2002");
    }

    [Fact]
    public void All_argument_effects_precede_option_validation()
    {
        var source = Source("ReadOnlySpan<char> text=['a'];Span<Range> ranges=stackalloc Range[2];return text.Split(options:(StringSplitOptions)4,separator:',',destination:Fail(ranges));",
            "static Span<Range> Fail(Span<Range> input){int zero=0;int effect=1/zero;return input;}");
        var failure = Assert.Throws<TargetInvocationException>(() => CSharpDifferentialTests.ExecuteCSharp(source));
        Assert.IsType<DivideByZeroException>(failure.InnerException);
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Contains("除数为零", Assert.Throws<SharpestPanicException>(() => compilation.Interpret()).Message);
    }

    [Fact]
    public void Standalone_options_do_not_load_split_helpers_or_position_types()
    {
        var compilation = FrontendTests.Compile(Source("var options=StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries;return (int)options==3?7:0;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.DoesNotContain(compilation.Hir!.Types, type => type.FullName is "System.Index" or "System.Range" or "Sharpest.CompilerRuntime.Text.SpanSplit");
    }

    [Fact]
    public void Same_named_user_methods_do_not_receive_the_options_guard()
    {
        var source = Source("ReadOnlySpan<char>.Empty.Split(Span<Range>.Empty,',');return Other.CheckOptions(-1);", types: "static class Other{public static int CheckOptions(int options)=>7;}");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        Assert.Equal(7, compilation.Interpret());
        Assert.NotEmpty(compilation.EmitLlvm());
    }

    [Fact]
    public void Source_options_can_shadow_the_facade_without_becoming_the_builtin_contract()
    {
        const string shadow = "namespace System{public enum StringSplitOptions{None=9}}";
        var ordinary = FrontendTests.Compile(Source("return (int)StringSplitOptions.None;", types: shadow));
        Assert.True(ordinary.Success, string.Join("\n", ordinary.Diagnostics));
        Assert.Equal(9, ordinary.Interpret());
        var split = FrontendTests.Compile(Source("ReadOnlySpan<char> text=['7'];Span<Range> ranges=stackalloc Range[2];return text.Split(ranges,',');", types: shadow));
        Assert.False(split.Success);
        Assert.Contains(split.Diagnostics, diagnostic => diagnostic.Code == "SHP3045");
    }

    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_split_preserves_ranges_capacity_options_and_destination_writes(bool optimize)
    {
        var source = Source("""
            ReadOnlySpan<char> text=[' ','a',' ',':',':',' ',':',':',' ','7',' ',':',':',' ','b',' '];
            Span<Range> ranges=stackalloc Range[2];
            int count=text.Split(ranges,[':',':'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            if(count!=2||ranges[0].Start.Value!=1||ranges[0].End.Value!=2)return 1;
            if(ranges[1].Start.Value!=9||text[ranges[1]][0]!='7'||ranges[1].End.Value!=15)return 2;
            ReadOnlySpan<char> spaces=['\u3000','7','\u00A0'];
            return spaces.SplitAny(ranges,ReadOnlySpan<char>.Empty,StringSplitOptions.RemoveEmptyEntries)==1&&spaces[ranges[0]][0]=='7'?7:0;
            """);
        Assert.Equal(7, CSharpDifferentialTests.ExecuteCSharp(source));
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "split.exe"), optimize);
        Assert.Equal(7, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }

    [WindowsTheory] [InlineData(true)]
    public async Task Native_unused_empty_split_still_validates_options(bool optimize)
    {
        var compilation = FrontendTests.Compile(Source("ReadOnlySpan<char>.Empty.Split(Span<Range>.Empty,',',(StringSplitOptions)4);return 7;"));
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, "split-options.exe"), optimize);
        Assert.Equal(70, (await ProcessRunner.RunAsync(build.ExecutablePath, [], timeout: TimeSpan.FromSeconds(10))).ExitCode);
    }
}
