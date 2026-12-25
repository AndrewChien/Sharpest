using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvFieldTests
{
    private static readonly Lazy<Func<char[],char,char,char,bool,int,int[][]>> Original=new(CreateOriginal);

    public static IEnumerable<object[]> Cases()
    {
        string[] samples=["","\n",";","a;b","\"\";\"x\"","\"a\"\"b\";c","\"a\\\"b\";c","\"a\\\\b\";c",
            "\"a\\\\b\\\"c\";d","\"a\nb\";c\r\n\"d\r\ne\";f","a;\"b\";","#comment\nh;v\na;b",
            "\"bad\"x\na;b","\"unfinished","a;\"unfinished\n","a;b\n\n;\r\nx;y",
            "\0;中;\ud800;\udfff;😀","\"\ud800\";\"\udfff\";\"😀\"","a;b;c;d;e;f;g;h\nx;y",
            "\"a\\xb\";c","\"a\\\\\\\"b\";c"," \t#\"ignored\r\na;b"];
        (char Delimiter,char Quote,char Escape)[] dialects=[(';','"','"'),(';','"','\\'),(',','\'','\\'),('\t','|','|'),('§','«','~')];
        int index=0;
        foreach(var dialect in dialects)
            foreach(var sample in samples)
            {
                string text=new(sample.Select(c=>c==';'?dialect.Delimiter:c=='"'?dialect.Quote:c=='\\'?dialect.Escape:c).ToArray());
                yield return ["dialect-"+index++,text,dialect.Delimiter,dialect.Quote,dialect.Escape,index%4==0,index%3==0?-1:(int)'#',index%5];
            }
        foreach(int length in new[]{0,1,510,511,512,513,1024})
            foreach(char escape in new[]{'"','\\'})
                yield return ["length-"+length+"-"+(int)escape,"\""+new string('a',length)+escape+"\"z\";tail",';','"',escape,false,-1,1];
        var random=new Random(1430053);
        char[] alphabet=['a','b',';','"','\\','\r','\n','#',' ','\t','\0','中'];
        for(int i=0;i<32;i++)
            yield return ["seeded-"+i,new string(Enumerable.Range(0,random.Next(0,96)).Select(_=>alphabet[random.Next(alphabet.Length)]).ToArray()),
                ';','"',i%2==0?'"':'\\',i%3==0,i%5==0?-1:(int)'#',i%6];
        yield return ["surrogate-dialect","\ud800a\udfff\ud800b\ud800\0x",'\0','\ud800','\udfff',false,-1,0];
        yield return ["equal-delimiter-quote",";a;;;b",';',';',';',false,-1,0];
        yield return ["equal-delimiter-escape","\"a;\"b\";c",';','"',';',false,-1,0];
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Every_field_code_unit_matches_original_GetSpan_and_GetString(string name,string input,char delimiter,char quote,char escape,bool skip,int comment,int capacity)
    {
        _=name;
        var compilation=CsvBufferReaderTests.Compile(Harness+"static int Main()=>"+Call(input,delimiter,quote,escape,skip,comment,capacity)+";}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources(stepLimit:30_000_000);
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(result.AllocationCount,result.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Native_fields_match_original_with_reused_scratch(bool optimize)
    {
        var calls=Cases().Select(c=>Call((string)c[1],(char)c[2],(char)c[3],(char)c[4],(bool)c[5],(int)c[6],(int)c[7]));
        var compilation=CsvBufferReaderTests.Compile(Harness+"static int Main(){"+string.Join("",calls.Select((c,i)=>"if("+c+"!=0)return "+(i+1)+";"))+"return 0;}}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-fields.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("reader.MoveNext(out error);return value.Length;","OWN")]
    [InlineData("reader.Reset(new char[]{'z'});return value.Length;","OWN")]
    [InlineData("var moved=reader;return value.Length;","OWN")]
    [InlineData("scratch[0]='z';return value.Length;","OWN")]
    [InlineData("scratch=new char[4];return value.Length;","OWN")]
    [InlineData("var other=reader.CurrentField(0,scratch);return value.Length+other.Length;","OWN")]
    [InlineData("value[0]='z';return 0;","SHP3006")]
    public void Field_views_protect_both_candidate_owners_and_are_readonly(string body,string code)
    {
        var compilation=CsvBufferReaderTests.Compile(Preamble+"static class Program{static int Main(){"+Setup+
            "char[] scratch=new char[4];var value=reader.CurrentField(0,scratch);"+body+"}}");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code.StartsWith(code,StringComparison.Ordinal));
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Last_use_allows_exact_scratch_reuse_reset_and_empty_lookup(bool optimize)
    {
        var compilation=CsvBufferReaderTests.Compile(Preamble+"static class Program{static int Main(){"+Setup+"""
            if(reader.CurrentFieldCount()!=2||reader.CurrentFieldLength(0)!=3)return 1;
            char[] scratch=new char[3];var first=reader.CurrentField(0,scratch);
            if(first.Length!=3||first[0]!='a'||first[1]!='"'||first[2]!='b')return 2;
            scratch[0]='z';
            var second=reader.CurrentField(1,scratch);if(second.Length!=1||second[0]!='x')return 3;
            if(scratch[0]!='z')return 4;
            char[] empty=new char[0];if(reader.CurrentField(1,empty)[0]!='x'||reader.CurrentField(99,empty).Length!=0)return 5;
            reader.Reset(new char[]{'q'});
            if(reader.CurrentFieldCount()!=0||reader.CurrentFieldLength(0)!=0||reader.CurrentField(0,empty).Length!=0)return 6;
            if(!reader.MoveNext(out error)||reader.CurrentField(0,empty)[0]!='q')return 7;
            if(reader.MoveNext(out error)||reader.CurrentFieldCount()!=0||reader.CurrentField(int.MaxValue,empty).Length!=0)return 8;
            return 0;}}
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-field-last-use.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Insufficient_capacity_and_negative_indices_panic(bool optimize)
    {
        foreach(string expression in new[]{"reader.CurrentField(0,scratch).Length","reader.CurrentField(-1,scratch).Length","reader.CurrentFieldLength(-1)"})
        {
            var compilation=CsvBufferReaderTests.Compile(Preamble+"static class Program{static int Main(){"+Setup+"char[] scratch=new char[2];return "+expression+";}}");
            Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
            Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
            using var directory=new TestDirectory();
            var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-field-panic.exe"),optimize);
            Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
        }
    }

    private const string Preamble="using System;using TinyCsvParser.Models;using TinyCsvParser.Native;";
    private const string Setup="var reader=CsvBufferReader.Create(new char[]{'\"','a','\"','\"','b','\"',';','x'},CsvOptions.Rfc4180,2);CsvMappingError? error;reader.MoveNext(out error);";
    private const string Harness=Preamble+"""
        static class Program{
            static int Run(char[] input,char delimiter,char quote,char escape,bool skip,int comment,int capacity,int[] expected){
                int scratchLength=input.Length+3;
                var reader=CsvBufferReader.Create(input,new(delimiter,quote,escape,SkipHeader:skip,CommentCharacter:comment<0?null:(char)comment),capacity);
                char[] scratch=new char[scratchLength];CsvMappingError? error;int at=1;
                for(int row=0;row<expected[0];row++){
                    if(!reader.MoveNext(out error))return 1;
                    if((int)reader.CurrentKind()!=expected[at++]||reader.CurrentRecordIndex()!=expected[at++]||
                        reader.CurrentLineNumber()!=expected[at++]||reader.CurrentLinesConsumed()!=expected[at++])return 2;
                    int count=expected[at++];if(reader.CurrentFieldCount()!=count)return 3;
                    for(int i=0;i<count+2;i++){
                        for(int k=0;k<scratch.Length;k++)scratch[k]=(char)0xabcd;
                        int length=expected[at++];if(reader.CurrentFieldLength(i)!=length)return 4;
                        bool written=i<count&&reader.CurrentRanges()[i].NeedsUnescape;
                        var value=reader.CurrentField(i,scratch);
                        if(value.Length!=length)return 5;
                        for(int k=0;k<length;k++)if(value[k]!=expected[at++])return 6;
                        for(int k=written?length:0;k<scratch.Length;k++)if(scratch[k]!=(char)0xabcd)return 7;
                    }
                }
                if(reader.MoveNext(out error)||reader.CurrentFieldCount()!=0||reader.CurrentFieldLength(0)!=0||reader.CurrentField(0,scratch).Length!=0)return 8;
                return at==expected.Length?0:9;
            }
        """;

    private static string Call(string input,char delimiter,char quote,char escape,bool skip,int comment,int capacity)
    {
        var rows=Original.Value(input.ToCharArray(),delimiter,quote,escape,skip,comment);
        string chars="new char[]{"+string.Join(",",input.Select(c=>"(char)"+(int)c))+"}";
        var values=new[]{rows.Length}.Concat(rows.SelectMany(r=>r));
        return "Run("+chars+",(char)"+(int)delimiter+",(char)"+(int)quote+",(char)"+(int)escape+","+(skip?"true":"false")+","+comment+","+capacity+",new int[]{"+string.Join(",",values)+"})";
    }

    private static Func<char[],char,char,char,bool,int,int[][]> CreateOriginal()
    {
        string directory=Path.Combine(AppContext.BaseDirectory,"TinyCsvParserOriginal");
        string parser=File.ReadAllText(Path.Combine(directory,"CsvParser.cs"));
        string Part(string from,string to){int start=parser.IndexOf(from,StringComparison.Ordinal),end=parser.IndexOf(to,start+from.Length,StringComparison.Ordinal);Assert.True(start>=0&&end>start);return parser[start..end];}
        string models=string.Join("\n",new[]{"CsvOptions","CsvFieldRange","CsvMappingError","CsvRow"}.Select(n=>
            File.ReadAllText(Path.Combine(directory,n+".cs")).Replace("namespace TinyCsvParser.Models;","").Replace("using System.Text;","").Replace("using System;","")));
        string lineReader=File.ReadAllText(Path.Combine(directory,"LineReader.cs")).Replace("namespace TinyCsvParser.Internals;","")
            .Replace("using System;","").Replace("using System.IO;","").Replace("using System.Text;","");
        string source="using System;using System.IO;using System.Text;using System.Collections.Generic;"+models+lineReader+"""
            public sealed class OriginalFields{
                private readonly CsvOptions _options;private enum ParseState{Normal,InQuotedField,AfterQuote}
                private OriginalFields(CsvOptions options){_options=options;}
                public static int[][] Run(char[] input,char delimiter,char quote,char escape,bool skip,int comment){
                    var value=new OriginalFields(new(delimiter,quote,escape,SkipHeader:skip,CommentCharacter:comment<0?null:(char)comment));
                    var reader=new LineReader(new StringReader(new string(input)),3);var builder=new StringBuilder();
                    var results=new List<int[]>();int recordIndex=0,lineNumber=1;bool initialized=false;
                    while(true){
                        var (line,consumed,malformed)=value.ReadLogicalRecordSync(reader,builder);
                        if(line==null&&consumed==0)break;
                        CsvMappingError? error=null;int kind=0,index=recordIndex,count=0;
                        CsvFieldRange[] ranges=new CsvFieldRange[(line?.Length??0)+1];
                        if(malformed){kind=2;index=recordIndex++;}
                        else if(value.IsComment(line)){kind=1;index=-1;}
                        else{
                            if(!initialized){initialized=true;if(skip){lineNumber+=consumed;continue;}}
                            index=recordIndex++;count=value.SplitLine(line,ranges,index,lineNumber,out bool overflow,out error);
                            if(overflow)throw new Exception("Oracle range capacity too small");
                            if(error!=null)kind=2;
                        }
                        var row=new List<int>{kind,index,lineNumber,consumed,count};
                        var fields=new CsvRow(line,ranges.AsSpan(0,count),value._options,index,lineNumber);
                        for(int i=0;i<count+2;i++){
                            var span=fields.GetSpan(i);var text=fields.GetString(i);
                            if(!span.SequenceEqual(text.AsSpan()))throw new Exception("Original field APIs disagree");
                            row.Add(span.Length);foreach(char c in span)row.Add(c);
                        }
                        results.Add(row.ToArray());lineNumber+=consumed;
                    }
                    return results.ToArray();
                }
            """+Part("    private (string? Content, int NewLines, bool IsMalformed) ReadLogicalRecordSync(","    private static async ValueTask SkipByteOrderMarkAsync(")+
            Part("    private int SplitLine(","    private bool IsComment(ReadOnlySequence<byte>")+"}";
        var compilation=CSharpCompilation.Create("OriginalCsvFields_"+Guid.NewGuid().ToString("N"),[CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream=new MemoryStream();var emit=compilation.Emit(stream);
        Assert.True(emit.Success,string.Join("\n",emit.Diagnostics));stream.Position=0;
        var context=new AssemblyLoadContext("OriginalCsvFields",isCollectible:true);
        return context.LoadFromStream(stream).GetType("OriginalFields")!.GetMethod("Run")!.CreateDelegate<Func<char[],char,char,char,bool,int,int[][]>>();
    }
}
