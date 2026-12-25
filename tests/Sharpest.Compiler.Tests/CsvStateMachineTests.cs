using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvStateMachineTests
{
    private static readonly string Probe = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","CsvSplitLine.sp"));
    private static readonly string OriginalDirectory = Path.Combine(AppContext.BaseDirectory,"TinyCsvParserOriginal");
    private static readonly (Func<char[],int,char,int[]> Values,Func<char[],int,char,string> Message) Original = CreateOriginal();
    private static readonly Lazy<string> NativeSource = new(CreateNativeSource);

    [Fact]
    public void Original_files_match_the_pinned_upstream_manifest()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(OriginalDirectory,"upstream.json")));
        Assert.Equal("1dd89c087df09f0547e449e3d10c5f563d33ee3e",manifest.RootElement.GetProperty("Commit").GetString());
        foreach(var file in manifest.RootElement.GetProperty("Files").EnumerateObject().Where(f => f.Name.EndsWith(".cs",StringComparison.Ordinal)))
            Assert.Equal(file.Value.GetProperty("SHA256").GetString(),Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(OriginalDirectory,file.Name)))));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Adapted_leaf_matches_original_ranges_flags_and_errors(string name,string line,int capacity,char escape)
    {
        _ = name;
        var main = Harness+"static int Main() => "+Call(line,capacity,escape)+"; }";
        var compilation = FrontendTests.Compile(Probe+main);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result = compilation.InterpretWithResources();
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(result.AllocationCount,result.DropCount);
        Assert.Equal((line.Length==0?2:3)+(Message(line,capacity,escape) is {Length:>0}?2:0),result.AllocationCount);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Native_leaf_checks_every_case_against_original(bool optimize)
    {
        var compilation = FrontendTests.Compile(Probe+NativeSource.Value);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret(stepLimit:10_000_000));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    public static IEnumerable<object[]> Cases()
    {
        string[] lines = ["", ";", ";;", "abc", "a;b;", "\"\"", "\"a;b\";c", "\"a\"\"b\";c", "\"a\\\"b\";c", "\"a\\\\b\";c", "\"a\"x", "a\"b", "\"unfinished", "\"a\\", "\"a\";", "\"\";\"\"", "a\nb;c", "\"a\r\nb\";c", "\0;中;\ud800", "\"\ud83d\ude00\";z"];
        for(int i=0;i<lines.Length;i++)
            foreach(char escape in new[]{'"','\\'})
                foreach(int capacity in new[]{0,1,3,8})
                    yield return [$"target-{i}-{(int)escape}-{capacity}",lines[i],capacity,escape];
        var random = new Random(1350045);
        char[] alphabet = ['a','b',';','"','\\','\r','\n','\0','中','\ud800'];
        for(int i=0;i<64;i++)
        {
            var line = new string(Enumerable.Range(0,random.Next(0,70)).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());
            yield return [$"seeded-{i}",line,random.Next(0,12),i%2==0?'"':'\\'];
        }
    }

    private static string Call(string line,int capacity,char escape)
    {
        var expected=Original.Values(line.ToCharArray(),capacity,escape);
        var message=Message(line,capacity,escape);
        return "Run("+Input(line)+","+capacity+",(char)"+(int)escape+",new int[]{"+string.Join(",",expected)+"},new byte[]{"+
            string.Join(",",message??[])+"},"+(message is not null?"true":"false")+")";
    }
    internal static int[] OriginalValues(string line,int capacity,char escape) => Original.Values(line.ToCharArray(),capacity,escape);
    internal static string OriginalMessage(string line,int capacity,char escape) => Original.Message(line.ToCharArray(),capacity,escape);
    internal static byte[]? Message(string line,int capacity,char escape)
    {
        var value=Original.Message(line.ToCharArray(),capacity,escape);
        try { return new System.Text.UTF8Encoding(false,true).GetBytes(value); }
        catch(System.Text.EncoderFallbackException) { return null; }
    }
    private static string Input(string line) => "new char[]{"+string.Join(",",line.Select(c => "(char)"+(int)c))+"}";

    private static string CreateNativeSource()
    {
        var checks = new List<string>();
        int index=0;
        foreach(var item in Cases())
        {
            string line=(string)item[1]; int capacity=(int)item[2]; char escape=(char)item[3];
            checks.Add("if("+Call(line,capacity,escape)+"!=0) return "+(++index)+";");
        }
        return Harness+"static int Main() {"+string.Join("\n",checks)+"return 0; } }";
    }

    // Compare every observation directly; no checksum can conceal differences.
    // Run slices away the sentinels and checks all slots, including unwritten ones.
    private const string Harness = """
        static class Program
        {
            static int Run(char[] line,int capacity,char escape,int[] expected,byte[] message,bool canFormat)
            {
                CsvOptions options=new() { Delimiter=';', QuoteChar='"', EscapeChar=escape };
                CsvFieldRange[] fields=new CsvFieldRange[capacity+2];
                for(int i=0;i<fields.Length;i++) fields[i]=new CsvFieldRange { Start=-11,Length=-13,IsQuoted=true,NeedsUnescape=true };
                bool overflow;
                int errorCode,errorPosition;
                CsvParseError? error;
                int count=CsvTokenizer.SplitLine(line,fields.AsSpan(1,capacity),in options,7,9,out overflow,out error);
                errorCode=0; errorPosition=0;
                if(error.HasValue)
                {
                    CsvParseError detail=error.Value;
                    if(detail.RecordIndex!=7 || detail.LineNumber!=9 || detail.ColumnIndex!=count) return 97;
                    errorCode=detail.Code; errorPosition=detail.Position;
                    if(canFormat)
                    {
                        string text=CsvTokenizer.FormatError(line,in detail);
                        var actual=text.AsBytes();
                        if(actual.Length!=message.Length) return 98;
                        for(int i=0;i<actual.Length;i++) if(actual[i]!=message[i]) return 99;
                    }
                }
                if(count!=expected[0] || (overflow?1:0)!=expected[1] || errorCode!=expected[2] || errorPosition!=expected[3]) return 1;
                for(int i=0;i<fields.Length;i++)
                    if(fields[i].Start!=expected[4+i*4] || fields[i].Length!=expected[5+i*4] ||
                        (fields[i].IsQuoted?1:0)!=expected[6+i*4] || (fields[i].NeedsUnescape?1:0)!=expected[7+i*4]) return i+2;
                return 0;
            }
        """;

    private static (Func<char[],int,char,int[]> Values,Func<char[],int,char,string> Message) CreateOriginal()
    {
        var tree=CSharpSyntaxTree.ParseText(CreateReference()+"""
            public static class OriginalProbe
            {
                public static string Message(char[] line,int capacity,char escape)
                {
                    var original=new OriginalLeaf(new CsvOptions(';','"',escape));
                    original.Run(line,new CsvFieldRange[capacity],out _,out var error);
                    return error?.Value??"";
                }
                public static int[] Evaluate(char[] line,int capacity,char escape)
                {
                    var options=new CsvOptions(';','"',escape);
                    var fields=new CsvFieldRange[capacity+2];
                    for(int i=0;i<fields.Length;i++) fields[i]=new CsvFieldRange(-11,-13,true,true);
                    int count=CsvTokenizer.SplitLine(line,fields.AsSpan(1,capacity),in options,out bool overflow,out int code,out int position);
                    int[] result=new int[4+fields.Length*4];
                    result[0]=count; result[1]=overflow?1:0; result[2]=code; result[3]=position;
                    for(int i=0;i<fields.Length;i++)
                    {
                        result[4+i*4]=fields[i].Start; result[5+i*4]=fields[i].Length;
                        result[6+i*4]=fields[i].IsQuoted?1:0; result[7+i*4]=fields[i].NeedsUnescape?1:0;
                    }
                    return result;
                }
            }
            """,new CSharpParseOptions(LanguageVersion.CSharp12));
        var compiler=CSharpCompilation.Create("OriginalCsv_"+Guid.NewGuid().ToString("N"),[tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var buffer=new MemoryStream();
        var emit=compiler.Emit(buffer);
        Assert.True(emit.Success,string.Join("\n",emit.Diagnostics));
        buffer.Position=0;
        var context=new AssemblyLoadContext("OriginalCsv",isCollectible:true);
        var assembly=context.LoadFromStream(buffer);
        var probe=assembly.GetType("OriginalProbe")!;
        return (probe.GetMethod("Evaluate")!.CreateDelegate<Func<char[],int,char,int[]>>(),
            probe.GetMethod("Message")!.CreateDelegate<Func<char[],int,char,string>>());
    }

    private static string CreateReference()
    {
        string parser=File.ReadAllText(Path.Combine(OriginalDirectory,"CsvParser.cs"));
        int start=parser.IndexOf("    private int SplitLine(",StringComparison.Ordinal);
        Assert.True(start>=0);
        int end=parser.IndexOf("    private bool IsComment(",start,StringComparison.Ordinal);
        Assert.True(end>start);
        string Model(string name) => File.ReadAllText(Path.Combine(OriginalDirectory,name+".cs"))
            .Replace("namespace TinyCsvParser.Models;","").Replace("using System.Text;","");
        return "using System; using System.Text;\n"+Model("CsvFieldRange")+Model("CsvOptions")+Model("CsvMappingError")+"""
            sealed class OriginalLeaf
            {
                private readonly CsvOptions _options;
                private enum ParseState { Normal, InQuotedField, AfterQuote }
                public OriginalLeaf(CsvOptions options) { _options=options; }
                public int Run(ReadOnlySpan<char> line,Span<CsvFieldRange> ranges,out bool overflow,out CsvMappingError? error)
                    => SplitLine(line,ranges,7,9,out overflow,out error);
            """+parser[start..end]+"}"+"""
            static class CsvTokenizer
            {
                public static int SplitLine(ReadOnlySpan<char> line,Span<CsvFieldRange> ranges,in CsvOptions options,out bool overflow,out int errorCode,out int errorPosition)
                {
                    var original=new OriginalLeaf(options);
                    int count=original.Run(line,ranges,out overflow,out var error);
                    errorCode=0; errorPosition=0;
                    if(error is { } e)
                    {
                        if(e.RecordIndex!=7 || e.LineNumber!=9 || e.ColumnIndex!=count) throw new Exception("Original error metadata changed");
                        errorCode=e.Value.StartsWith("Unexpected quote character",StringComparison.Ordinal)?1:2;
                        int start=e.Value.LastIndexOf("position ",StringComparison.Ordinal)+9;
                        int end=e.Value.IndexOf('.',start);
                        errorPosition=int.Parse(e.Value.AsSpan(start,end-start));
                    }
                    return count;
                }
            }
            """;
    }
}
