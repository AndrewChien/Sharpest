using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvRowTests
{
    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs", "TinyCsvParser", name + ".sp"));
    private static string Text => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestInputs", "Utf16String.sp"));
    private const string Preamble = "using System;using Sharpest.Text;using TinyCsvParser.Models;using TinyCsvParser.Native;";
    internal static Compilation Compile(string source, bool reader = false, bool lengthCandidate = false)
    {
        var files = new List<SourceFile> { new("probe.sp", source), new("Utf16String.sp", Text),
            new("CsvRow.sp", lengthCandidate ? File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","CsvRowLengthCandidate.sp")) : Read("CsvRow")),
            new("CsvOptions.sp", Read("CsvOptions")), new("CsvFieldRange.sp", Read("CsvFieldRange")) };
        if (reader) foreach (string name in new[] { "CsvBufferReader", "CsvTokenizer", "CsvMappingError" }) files.Add(new(name + ".sp", Read(name)));
        return Compilation.Create(files.ToArray());
    }

    public static IEnumerable<object[]> Cases()
    {
        string[] texts = ["", "a", "\"\"", "abc", "\"a\"", "\"a\"\"b\"", "\"a\\\"b\"", "\"a\\\\b\"", "\"a\\xb\"", "\"a\\\\b\\\"c\"",
            "\"\0中\ud800\udfff😀\r\n\"", "\"\\\"", "\"\"\"", "\"a\\\"\"", "\"\\\\\"", "\"a\u0301\"", "\"\uffff\udfff\ud800\0\""];
        foreach (char escape in new[] { '"', '\\', '\udfff' })
            foreach (string text in texts)
                for (int flags = 0; flags < 4; flags++)
                    if ((flags & 2) == 0 || text.Length >= 2)
                        yield return [text, flags, (int)'"', (int)escape];
        foreach (int length in new[] { 510, 511, 512, 513, 1024 })
            yield return ["\"" + new string('a', length) + "\"\"z\"", 3, (int)'"', (int)'"'];
        yield return ["«a~«b~~c«", 3, (int)'«', (int)'~'];
    }

    private static readonly Lazy<Func<char[], int, int, int, int[][]>> Original = new(() =>
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "TinyCsvParserOriginal");
        var trees = new[] { "CsvRow", "CsvOptions", "CsvFieldRange" }.Select(n => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(directory, n + ".cs")))).ToList();
        trees.Add(CSharpSyntaxTree.ParseText("""
            using System;using TinyCsvParser.Models;
            public static class OriginalProbe {
                public static int[][] Run(char[] raw,int flags,int quote,int escape) {
                    CsvFieldRange[] ranges={new(1,raw.Length,(flags&1)!=0,(flags&2)!=0)};
                    char[] line=new char[raw.Length+2];raw.CopyTo(line,1);
                    CsvRow row=new(line,ranges,new(';',(char)quote,(char)escape),17,23);
                    int[] Copy(ReadOnlySpan<char> s){int[] a=new int[s.Length];for(int i=0;i<a.Length;i++)a[i]=s[i];return a;}
                    return new[]{Copy(row.GetSpan(0)),Copy(row.GetString(0)),Copy(row.GetSpan(1)),Copy(row.GetString(int.MaxValue))};
                }
            }
            """));
        var compilation = CSharpCompilation.Create("OriginalRow_" + Guid.NewGuid().ToString("N"), trees,
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var buffer = new MemoryStream(); var emit = compilation.Emit(buffer);
        Assert.True(emit.Success, string.Join("\n", emit.Diagnostics)); buffer.Position = 0;
        var assembly = new AssemblyLoadContext("OriginalRow", isCollectible: true).LoadFromStream(buffer);
        return assembly.GetType("OriginalProbe")!.GetMethod("Run")!.CreateDelegate<Func<char[], int, int, int, int[][]>>();
    });
    public static IEnumerable<object[]> LengthScanCases()
    {
        foreach(int length in new[]{0,1,7,8,15,16,17,31,32,33,63,64,65,257,1024})
        {
            string literal=new('a',length);
            yield return ["\""+literal+"\"",3,34,34];
            yield return ["\""+literal+"\"\"z\"",3,34,34];
            if(length>0)yield return ["\""+string.Concat(Enumerable.Repeat("\"\"",length))+"\"",3,34,34];
            yield return ["\""+literal+"~x~\"中\0\ud800\udfff~~"+literal+"~\"",3,34,126];
        }
    }
    [Theory] [MemberData(nameof(LengthScanCases))]
    public void Candidate_length_scan_preserves_full_fields(string raw,int flags,int quote,int escape)
    {
        var c=Compile(Harness+"static int Main()=>"+Call([raw,flags,quote,escape])+";}",lengthCandidate:true);
        Assert.True(c.Success,string.Join("\n",c.Diagnostics));var result=c.InterpretWithResources(stepLimit:10_000_000);
        Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_candidate_length_scan_matches_all_original_fields(bool optimize)
    {
        var cases=Cases().Concat(LengthScanCases());
        var c=Compile(Harness+"static int Main(){"+string.Join("",cases.Select(v=>"if("+Call(v)+"!=0)return 1;"))+"return 0;}}",lengthCandidate:true);
        await Native(c,optimize,0);
    }
    private static string Array(IEnumerable<int> values, string type) => "new " + type + "[]{" + string.Join(",", values.Select(v => "(" + type + ")" + v)) + "}";
    private static string Call(object[] item)
    {
        string raw = (string)item[0]; int flags = (int)item[1], quote = (int)item[2], escape = (int)item[3];
        var expected = Original.Value(raw.ToCharArray(), flags, quote, escape);
        Assert.Empty(expected[2]); Assert.Empty(expected[3]);
        return "Run(" + Array(raw.Select(c => (int)c), "char") + "," + flags + "," + quote + "," + escape + "," + Array(expected[0], "int") + "," + Array(expected[1], "int") + ")";
    }
    private const string Harness = Preamble + """
        static class Program {
            static int Run(char[] raw,int flags,int quote,int escape,int[] spanExpected,int[] textExpected) {
                char[] line=new char[raw.Length+2];for(int i=0;i<raw.Length;i++)line[i+1]=raw[i];
                CsvFieldRange[] ranges={new(1,raw.Length,(flags&1)!=0,(flags&2)!=0)};
                CsvRow row=new(line,ranges,new(';',(char)quote,(char)escape),17,23);
                if(row.Count!=1||row.RecordIndex!=17||row.LineNumber!=23||row.GetSpanLength(0)!=spanExpected.Length)return 1;
                char[] scratch=new char[spanExpected.Length+2];for(int i=0;i<scratch.Length;i++)scratch[i]=(char)0xabcd;
                var span=row.GetSpan(0,scratch);
                if(span.Length!=spanExpected.Length)return 2;
                for(int i=0;i<span.Length;i++)if(span[i]!=spanExpected[i])return 3;
                for(int i=(flags&2)!=0?span.Length:0;i<scratch.Length;i++)if(scratch[i]!=(char)0xabcd)return 4;
                char[] exact=new char[spanExpected.Length];var next=row.GetSpan(0,exact);
                for(int i=0;i<next.Length;i++)if(next[i]!=spanExpected[i])return 5;
                var text=row.GetString(0);
                if(row.GetSpanLength(1)!=0||row.GetSpan(int.MaxValue,Span<char>.Empty).Length!=0||row.GetString(1).Length!=0)return 6;
                for(int i=0;i<line.Length;i++)line[i]='z';for(int i=0;i<scratch.Length;i++)scratch[i]='q';
                ranges[0]=new(0,0,false,false);
                if(text.Length!=textExpected.Length)return 7;
                for(int i=0;i<text.Length;i++)if(text[i]!=textExpected[i])return 8;
                return 0;
            }
        """;
    [Theory] [MemberData(nameof(Cases))]
    public void Full_values_and_flag_precedence_match_pinned_original(string raw, int flags, int quote, int escape)
    {
        var c = Compile(Harness + "static int Main()=>" + Call([raw, flags, quote, escape]) + ";}");
        Assert.True(c.Success, string.Join("\n", c.Diagnostics));
        var result = c.InterpretWithResources(stepLimit: 10_000_000);
        Assert.Equal(0, result.ExitCode); Assert.Equal(result.AllocationCount, result.DropCount);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Native_values_and_retained_ownership_match_original(bool optimize)
    {
        var c = Compile(Harness + "static int Main(){" + string.Join("", Cases().Select((v, i) => "if(" + Call(v) + "!=0)return " + (i + 1) + ";")) + "return 0;}}");
        await Native(c, optimize, 0);
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Owned_row_text_survives_reader_movement_reset_and_return(bool optimize)
    {
        var c = Compile(Preamble + """
            static class Program {
                static Utf16String Read() {
                    var reader=CsvBufferReader.Create(new char[]{'"','a','"','"','b','"','\n','x'},CsvOptions.Rfc4180,0);
                    CsvMappingError? error;
                    if(!reader.MoveNext(out error))return Utf16String.Empty;
                    CsvRow row=new(reader.CurrentText(),reader.CurrentRanges(),CsvOptions.Rfc4180,reader.CurrentRecordIndex(),reader.CurrentLineNumber());
                    var text=row.GetString(0);
                    if(!reader.MoveNext(out error))return Utf16String.Empty;
                    reader.Reset(new char[0]);
                    return text;
                }
                static int Main(){var text=Read();return text.Length==3&&text[0]=='a'&&text[1]=='"'&&text[2]=='b'?0:1;}
            }
            """, reader: true);
        await Native(c, optimize, 0);
    }
    private const string Setup = "char[] line={'\"','a','\"','\"','b','\"'};CsvFieldRange[] ranges={new(0,6,true,true)};CsvRow row=new(line,ranges,CsvOptions.Rfc4180,0,1);char[] scratch=new char[4];";
    [Theory]
    [InlineData("line[1]='x';return row.Count;")]
    [InlineData("ranges[0]=new(0,0,false,false);return row.Count;")]
    [InlineData("var value=row.GetSpan(0,scratch);line[1]='x';return value.Length;")]
    [InlineData("var value=row.GetSpan(0,scratch);ranges[0]=new(0,0,false,false);return value.Length;")]
    [InlineData("var value=row.GetSpan(0,scratch);scratch[0]='x';return value.Length;")]
    [InlineData("var value=row.GetSpan(0,scratch);scratch=new char[4];return value.Length;")]
    [InlineData("var value=row.GetSpan(0,scratch);var other=row.GetSpan(0,scratch);return value.Length+other.Length;")]
    [InlineData("var value=row.GetString(0);var span=value.AsSpan();value=Utf16String.Empty;return span.Length;")]
    public void Active_borrows_reject_source_invalidation(string body)
    {
        var c = Compile(Preamble + "static class Program{static int Main(){" + Setup + body + "}}");
        Assert.False(c.Success); Assert.Contains(c.Diagnostics, d => d.Code.StartsWith("OWN", StringComparison.Ordinal));
    }
    [Fact]
    public void Temporary_owned_text_cannot_escape_as_a_span()
    {
        var c = Compile(Preamble + "static class Program{static ReadOnlySpan<char> Bad(){" + Setup + "return row.GetString(0).AsSpan();}static int Main()=>0;}");
        Assert.False(c.Success); Assert.Throws<InvalidOperationException>(() => c.EmitLlvm());
    }
    [WindowsTheory] [InlineData(false)] [InlineData(true)]
    public async Task Negative_indices_malformed_ranges_and_short_scratch_panic(bool optimize)
    {
        foreach (string expression in new[] { "row.GetSpan(-1,scratch).Length", "row.GetString(-1).Length", "row.GetSpanLength(-1)", "row.GetSpan(0,limited[..2]).Length" })
            await Native(Compile(Preamble + "static class Program{static int Main(){" + Setup + "Span<char> limited=scratch;return " + expression + ";}}"), optimize, 70);
        foreach (string range in new[] { "new(-1,2,false,false)", "new(0,99,false,false)", "new(0,1,true,true)", "new(0,0,false,true)" })
            foreach (string expression in new[] { "row.GetSpan(0,scratch).Length", "row.GetSpanLength(0)" })
                await Native(Compile(Preamble + "static class Program{static int Main(){char[] line={'a'};CsvFieldRange[] ranges={" + range + "};CsvRow row=new(line,ranges,CsvOptions.Default,0,0);char[] scratch=new char[4];return " + expression + ";}}"), optimize, 70);
    }
    internal static IEnumerable<(string Source, string[] Events)> ResourceTraces()
    {
        string Block(string source) { int start = source.IndexOf("namespace ", StringComparison.Ordinal), end = source.IndexOf(';', start); return source[start..end] + "{" + source[(end + 1)..] + "}"; }
        string all = string.Concat(new[] { "CsvRow", "CsvOptions", "CsvFieldRange" }.Select(n => Block(Read(n)))) + Block(Text);
        string Program(string body) => Preamble + "using Sharpest.CompilerServices;" + all + "static class Program{public static int Main(){" + body + "return 0;}}";
        yield return (Program("char[] line=new char[0];CsvFieldRange[] ranges=new CsvFieldRange[0];CsvRow row=new(line,ranges,CsvOptions.Default,0,0);var text=row.GetString(0);if(row.GetSpan(0,Span<char>.Empty).Length!=0)return 1;"), []);
        yield return (Program(Setup + "var value=row.GetSpan(0,scratch);if(value[1]!='\"')return 1;"), ["a1:12", "a2:12", "a3:8", "d3", "d2", "d1"]);
        yield return (Program(Setup + "var value=row.GetString(0);line[1]='z';if(value[0]!='a'||value.Length!=3)return 1;"), ["a1:12", "a2:12", "a3:8", "a4:6", "d4", "d3", "d2", "d1"]);
    }
    private static async Task Native(Compilation c, bool optimize, int expected)
    {
        Assert.True(c.Success, string.Join("\n", c.Diagnostics));
        if (expected == 70) Assert.Throws<SharpestPanicException>(() => c.Interpret());
        else Assert.Equal(expected, c.Interpret(stepLimit: 30_000_000));
        using var directory = new TestDirectory(); var build = await NativeBuild.BuildAsync(c, Path.Combine(directory.Path, "row.exe"), optimize);
        Assert.Equal(expected, (await ProcessRunner.RunAsync(build.ExecutablePath, [])).ExitCode);
    }
}
