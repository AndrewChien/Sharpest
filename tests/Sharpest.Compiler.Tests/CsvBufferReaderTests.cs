using System.Runtime.Loader;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class CsvBufferReaderTests
{
    private static readonly string[] Modules=["CsvMappingError","CsvFieldRange","CsvOptions","CsvTokenizer","CsvBufferReader"];
    private static readonly Lazy<Func<char[],char,bool,int,int[][]>> Original=new(CreateOriginal);

    internal static Compilation Compile(string harness)=>Compilation.Create(Modules.Select(name=>new SourceFile(name+".sp",Module(name)))
        .Append(new SourceFile("probe.sp",harness)).ToArray());
    private static string Module(string name)=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","TinyCsvParser",name+".sp"));

    public static IEnumerable<object[]> Cases()
    {
        string[] inputs=["","\n","\r","\r\n","a;b","a;b\n","a;b\r\nc;d\re;f\n", ";;\n\n;", "\"a\nb\";c\n", "\"a\r\nb\";c\r\n", "\"a\rb\";c\r",
            "\"a\"\"b\";c\n", "\"a\\\"b\";c\n", "\"a\\\\b\";c\n", "a\"b\nc;d\n", "\"a\"x\ny;z\n", "\"unfinished", "\"unfinished\n", "\"unfinished\r\n",
            "#\"ignored\na;b\n", " \t#\"comment\"\na;b\n", "#one\n#two\nh1;h2\na;b\n", "\nh1;h2\na;b\n", "a;b;c;d;e;f;g;h\nx;y\n", "\0;中;\ud800\n",
            "\"😀\";\0\n", "\"\";\"\"\n", "a;\"b\nc\nd\";e\nz\n", "a\"\n\"b\nc\n", "#one\r\n\"open\r", "\ufeff#ordinary\n", "\u200b#ordinary\n"];
        int index=0;
        foreach(var input in inputs)
            foreach(char escape in new[]{'"','\\'})
                foreach(bool skip in new[]{false,true})
                    yield return ["target-"+index++,input,escape,skip,index%3==0?-1:(int)'#',index%5];
        foreach(char space in Enumerable.Range(0,65536).Select(i=>(char)i).Where(char.IsWhiteSpace).Concat(new[]{'\u180e','\u200b','\ufeff'}))
            yield return ["space-"+(int)space,space+"#\"comment\na;b\n",'"',false,(int)'#',0];
        var random=new Random(1420052);
        char[] alphabet=['a','b',';','"','\\','\r','\n','#',' ','\t','\0','中'];
        for(int i=0;i<32;i++)
            yield return ["seeded-"+i,new string(Enumerable.Range(0,random.Next(0,90)).Select(_=>alphabet[random.Next(alphabet.Length)]).ToArray()),
                i%2==0?'"':'\\',i%3==0,i%5==0?-1:(int)'#',i%6];
        foreach(int length in new[]{7,8,9,15,16,17,31,32,33,63,64,65,127})
        {
            yield return ["line-vector-boundary-"+length,
                new string('中',length)+";x\r\n"+new string('a',length)+";y\r"+new string('b',length)+";z\n"+new string('q',length)+";e",
                '"',false,(int)'#',length%3];
            yield return ["quoted-vector-boundary-"+length,
                "\""+new string('\ud800',length)+"\r\n"+new string('中',length)+"\";y\n#comment\r\n\""+new string('a',length)+"\r",
                '"',false,(int)'#',length%3];
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Logical_records_fields_and_errors_match_original_sync_reader(string name,string input,char escape,bool skip,int comment,int capacity)
    {
        _=name;
        var compilation=Compile(Harness+"static int Main()=>"+Call(input,escape,skip,comment,capacity)+";}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources(stepLimit:10_000_000);
        Assert.Equal(0,result.ExitCode);
        Assert.Equal(result.AllocationCount,result.DropCount);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Native_reader_checks_every_observation_against_original(bool optimize)
    {
        var calls=Cases().Select(c=>Call((string)c[1],(char)c[2],(bool)c[3],(int)c[4],(int)c[5]));
        var compilation=Compile(Harness+"static int Main(){"+string.Join("",calls.Select((c,i)=>"if("+c+"!=0)return "+(i+1)+";"))+"return 0;}}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-reader.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [Theory]
    [InlineData("var text=reader.CurrentText();reader.MoveNext(out error);return text.Length;")]
    [InlineData("var ranges=reader.CurrentRanges();reader.MoveNext(out error);return ranges.Length;")]
    [InlineData("var text=reader.CurrentText();reader.Reset(new char[]{'x'});return text.Length;")]
    [InlineData("var ranges=reader.CurrentRanges();reader.Reset(new char[]{'x'});return ranges.Length;")]
    [InlineData("var moved=reader;return reader.RangeCapacity();")]
    public void Views_and_moves_protect_the_owned_reader(string body)
    {
        var compilation=Compile(Preamble+"static class Program{static int Main(){var reader=CsvBufferReader.Create(new char[]{'a'},CsvOptions.Rfc4180,1);CsvMappingError? error;"+body+"}}");
        Assert.False(compilation.Success);
        Assert.Contains(compilation.Diagnostics,d=>d.Code.StartsWith("OWN",StringComparison.Ordinal));
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Reset_reuses_ranges_and_ends_the_previous_view_at_last_use(bool optimize)
    {
        var compilation=Compile(Preamble+"""
            static class Program{static int Main(){
                var reader=CsvBufferReader.Create(new char[]{'h','\n','a',';','b'},new(';','"','"',SkipHeader:true),0);
                CsvMappingError? error;
                if(reader.HasCurrent()||reader.CurrentText().Length!=0||reader.CurrentRanges().Length!=0)return 1;
                if(!reader.MoveNext(out error)||error is not null)return 2;
                var first=reader.CurrentRanges();if(first.Length!=2)return 3;
                int capacity=reader.RangeCapacity();
                reader.Reset(new char[]{'h','\r','\n','x'});
                if(reader.HasCurrent()||reader.RangeCapacity()!=capacity)return 4;
                if(!reader.MoveNext(out error)||reader.CurrentLineNumber()!=2||reader.CurrentText()[0]!='x')return 5;
                if(reader.MoveNext(out error)||reader.HasCurrent()||error is not null)return 6;
                if(reader.CurrentText().Length!=0||reader.CurrentRanges().Length!=0||reader.CurrentRecordIndex()!=-1)return 7;
                if(reader.MoveNext(out error)||error is not null)return 8;
                return 0;
            }}
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Equal(0,compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-reset.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Unencodable_owned_error_preserves_the_existing_panic_contract(bool optimize)
    {
        var compilation=Compile(Preamble+"static class Program{static int Main(){var reader=CsvBufferReader.Create(new char[]{'\"','a','\"',(char)0xd800},CsvOptions.Rfc4180,1);CsvMappingError? error;reader.MoveNext(out error);return 99;}}");
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        Assert.Throws<SharpestPanicException>(()=>compilation.Interpret());
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-surrogate.exe"),optimize);
        Assert.Equal(70,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    [WindowsTheory]
    [InlineData(false)] [InlineData(true)]
    public async Task Eof_clears_the_previous_owned_error_and_reset_restores_header_state(bool optimize)
    {
        var compilation=Compile(Preamble+"""
            static class Program{static int Main(){
                var reader=CsvBufferReader.Create(new char[]{'h','\n','"','a','"','x'},new(';','"','"',SkipHeader:true),0);
                CsvMappingError? error;
                if(!reader.MoveNext(out error)||error is null||reader.CurrentKind()!=CsvRecordKind.Error)return 1;
                for(int i=0;i<3;i++){
                    if(reader.MoveNext(out error)||error is not null||reader.HasCurrent())return 2;
                    if(reader.CurrentKind()!=CsvRecordKind.Data||reader.CurrentRecordIndex()!=-1||
                        reader.CurrentLineNumber()!=0||reader.CurrentLinesConsumed()!=0||
                        reader.CurrentText().Length!=0||reader.CurrentRanges().Length!=0)return 3;
                }
                int capacity=reader.RangeCapacity();
                reader.Reset(new char[]{'h'});
                if(reader.MoveNext(out error)||error is not null||reader.HasCurrent()||reader.RangeCapacity()!=capacity)return 4;
                reader.Reset(new char[]{'h','\r','\n','z'});
                if(!reader.MoveNext(out error)||error is not null||reader.CurrentRecordIndex()!=0||
                    reader.CurrentLineNumber()!=2||reader.CurrentText()[0]!='z')return 5;
                if(reader.MoveNext(out error)||error is not null)return 6;
                return 0;
            }}
            """);
        Assert.True(compilation.Success,string.Join("\n",compilation.Diagnostics));
        var result=compilation.InterpretWithResources();Assert.Equal(0,result.ExitCode);Assert.Equal(result.AllocationCount,result.DropCount);
        using var directory=new TestDirectory();
        var build=await NativeBuild.BuildAsync(compilation,Path.Combine(directory.Path,"csv-eof.exe"),optimize);
        Assert.Equal(0,(await ProcessRunner.RunAsync(build.ExecutablePath,[])).ExitCode);
    }

    internal static IEnumerable<(string Source,string[] Events)> ResourceTraces()
    {
        string Shared(string body)=>"using System;using Sharpest.CompilerServices;using TinyCsvParser.Models;using TinyCsvParser.Native;"+
            string.Join("\n",Modules.Select(n=>{
                var source=Module(n);
                int start=source.IndexOf("namespace ",StringComparison.Ordinal),end=source.IndexOf(';',start);
                return source[start..end]+"{"+source[(end+1)..]+"}";
            }))+"static class Program{public static int Main(){"+body+"return 0;}}";
        yield return (Shared("var reader=CsvBufferReader.Create(new char[0],CsvOptions.Rfc4180,0);CsvMappingError? error;reader.MoveNext(out error);"),[]);
        yield return (Shared("var reader=CsvBufferReader.Create(new char[]{(char)34,'a',(char)34,'x'},CsvOptions.Rfc4180,1);CsvMappingError? error;reader.MoveNext(out error);if(error is null)return 1;if(reader.MoveNext(out error)||error is not null)return 2;if(reader.MoveNext(out error)||error is not null)return 3;"),["a1:8","a2:12","a3:59","d3","d1","d2"]);
        yield return (Shared("var reader=CsvBufferReader.Create(new char[]{'a',';','b','\\n','c',';','d','\\n'},CsvOptions.Rfc4180,1);CsvMappingError? error;while(reader.MoveNext(out error)){}"),["a1:16","a2:12","a3:24","d2","d1","d3"]);
        yield return (Shared("var reader=CsvBufferReader.Create(new char[]{'a',';','b',';','c'},CsvOptions.Rfc4180,0);CsvMappingError? error;reader.MoveNext(out error);"),["a1:10","a2:12","a3:24","d2","a4:48","d3","d1","d4"]);
        yield return (Shared("var reader=CsvBufferReader.Create(new char[]{'a','b'},CsvOptions.Rfc4180,2);reader.Reset(new char[]{'c','d'});"),["a1:4","a2:24","a3:4","d1","d3","d2"]);
        yield return (Shared("var reader=CsvBufferReader.Create(new char[]{'a',';','b'},CsvOptions.Rfc4180,2);char[] scratch=new char[0];CsvMappingError? error;reader.MoveNext(out error);if(reader.CurrentField(0,scratch)[0]!='a'||reader.CurrentField(1,scratch)[0]!='b')return 1;"),["a1:6","a2:24","d1","d2"]);
        yield return (Shared("var reader=CsvBufferReader.Create(new char[]{'\\\"','a','\\\"','\\\"','b','\\\"',';','x','\\n','\\\"','c','\\\"','\\\"','d','\\\"',';','y'},CsvOptions.Rfc4180,2);char[] scratch=new char[3];CsvMappingError? error;int count=0;while(reader.MoveNext(out error)){var field=reader.CurrentField(0,scratch);if(field.Length!=3||field[1]!='\\\"')return 1;count++;}if(count!=2)return 2;"),["a1:34","a2:24","a3:6","d3","d1","d2"]);
        yield return (Shared("var reader=CsvBufferReader.Create(new char[]{'\\\"',(char)0xd800,'\\\"','\\\"',(char)0xdc00,'\\\"'},CsvOptions.Rfc4180,1);char[] scratch=new char[3];CsvMappingError? error;reader.MoveNext(out error);var field=reader.CurrentField(0,scratch);if(field[0]!=(char)0xd800||field[1]!='\\\"'||field[2]!=(char)0xdc00)return 1;"),["a1:12","a2:12","a3:6","d3","d1","d2"]);
    }

    private const string Preamble="using System;using TinyCsvParser.Native;using TinyCsvParser.Models;";
    private const string Harness=Preamble+"""
        static class Program{
            static int Check(ref CsvBufferReader reader,in CsvMappingError? error,in int[] expected){
                if(!reader.HasCurrent()||(int)reader.CurrentKind()!=expected[0]||reader.CurrentRecordIndex()!=expected[1]||
                    reader.CurrentLineNumber()!=expected[2]||reader.CurrentLinesConsumed()!=expected[3])return 1;
                var text=reader.CurrentText();int at=4;int length=expected[at++];
                if(text.Length!=length)return 2;
                for(int i=0;i<text.Length;i++)if(text[i]!=expected[at++])return 3;
                var fields=reader.CurrentRanges();int count=expected[at++];
                if(fields.Length!=count)return 4;
                for(int i=0;i<count;i++){
                    if(fields[i].Start!=expected[at++]||fields[i].Length!=expected[at++]||
                        (fields[i].IsQuoted?1:0)!=expected[at++]||(fields[i].NeedsUnescape?1:0)!=expected[at++])return 5;
                }
                if((error is not null)!=(expected[at++]!=0))return 6;
                return at;
            }
            static int Run(char[] input,char escape,bool skip,int comment,int capacity,int[] expected){
                CsvOptions options=new(';','"',escape,SkipHeader:skip,CommentCharacter:comment<0?null:(char)comment);
                var reader=CsvBufferReader.Create(input,options,capacity);CsvMappingError? error;
                int at=1;
                for(int record=0;record<expected[0];record++){
                    if(!reader.MoveNext(out error))return 10;
                    int rowLength=expected[at++];int[] row=new int[rowLength];
                    for(int i=0;i<rowLength;i++)row[i]=expected[at+i];at+=rowLength;
                    int end=Check(ref reader,in error,row);
                    if(end<7)return 11;
                    if(error is not null){
                        CsvMappingError detail=(CsvMappingError)error;
                        if(detail.RecordIndex!=row[end++]||detail.LineNumber!=row[end++]||detail.ColumnIndex!=row[end++])return 12;
                        var bytes=detail.Value.AsBytes();int length=row[end++];if(bytes.Length!=length)return 13;
                        for(int i=0;i<bytes.Length;i++)if(bytes[i]!=row[end++])return 14;
                    }
                    if(end!=rowLength)return 15;
                }
                if(reader.MoveNext(out error)||error is not null||reader.HasCurrent()||reader.CurrentText().Length!=0||reader.CurrentRanges().Length!=0)return 16;
                return at==expected.Length?0:17;
            }
        """;

    private static string Input(string value)=>"new char[]{"+string.Join(",",value.Select(c=>"(char)"+(int)c))+"}";
    private static string Call(string input,char escape,bool skip,int comment,int capacity)
    {
        var rows=Original.Value(input.ToCharArray(),escape,skip,comment);
        var flattened=new[]{rows.Length}.Concat(rows.SelectMany(r=>new[]{r.Length}.Concat(r)));
        return "Run("+Input(input)+",(char)"+(int)escape+","+(skip?"true":"false")+","+comment+","+capacity+",new int[]{"+string.Join(",",flattened)+"})";
    }

    private static Func<char[],char,bool,int,int[][]> CreateOriginal()
    {
        string directory=Path.Combine(AppContext.BaseDirectory,"TinyCsvParserOriginal");
        string parser=File.ReadAllText(Path.Combine(directory,"CsvParser.cs"));
        string Part(string from,string to){int start=parser.IndexOf(from,StringComparison.Ordinal),end=parser.IndexOf(to,start+from.Length,StringComparison.Ordinal);Assert.True(start>=0&&end>start);return parser[start..end];}
        string model=string.Join("\n",new[]{"CsvOptions","CsvFieldRange","CsvMappingError"}.Select(n=>
            File.ReadAllText(Path.Combine(directory,n+".cs")).Replace("namespace TinyCsvParser.Models;","").Replace("using System.Text;","")));
        string lineReader=File.ReadAllText(Path.Combine(directory,"LineReader.cs")).Replace("namespace TinyCsvParser.Internals;","")
            .Replace("using System;","").Replace("using System.IO;","").Replace("using System.Text;","");
        string source="using System;using System.IO;using System.Text;using System.Collections.Generic;"+model+lineReader+"""
            public sealed class OriginalReader{
                private readonly CsvOptions _options;private enum ParseState{Normal,InQuotedField,AfterQuote}
                private OriginalReader(CsvOptions options){_options=options;}
                public static int[][] Run(char[] input,char escape,bool skip,int comment){
                    var value=new OriginalReader(new(';','"',escape,SkipHeader:skip,CommentCharacter:comment<0?null:(char)comment));
                    var reader=new LineReader(new StringReader(new string(input)),3);var builder=new StringBuilder();
                    var results=new List<int[]>();int recordIndex=0,lineNumber=1;bool initialized=false;
                    while(true){
                        var (line,consumed,malformed)=value.ReadLogicalRecordSync(reader,builder);
                        if(line==null&&consumed==0)break;
                        CsvMappingError? error=null;int kind=0,index=recordIndex,count=0;
                        CsvFieldRange[] ranges=new CsvFieldRange[(line?.Length??0)+1];
                        if(malformed){kind=2;index=recordIndex++;error=new(index,lineNumber,0,"Unclosed quote at end of file");}
                        else if(value.IsComment(line)){kind=1;index=-1;}
                        else{
                            if(!initialized){initialized=true;if(skip){lineNumber+=consumed;continue;}}
                            index=recordIndex++;count=value.SplitLine(line,ranges,index,lineNumber,out bool overflow,out error);
                            if(overflow)throw new Exception("Oracle range capacity too small");
                            if(error!=null)kind=2;
                        }
                        var row=new List<int>{kind,index,lineNumber,consumed,line!.Length};
                        foreach(char c in line)row.Add(c);row.Add(count);
                        for(int i=0;i<count;i++){var r=ranges[i];row.Add(r.Start);row.Add(r.Length);row.Add(r.IsQuoted?1:0);row.Add(r.NeedsUnescape?1:0);}
                        row.Add(error.HasValue?1:0);
                        if(error is {} e){row.Add(e.RecordIndex);row.Add(e.LineNumber);row.Add(e.ColumnIndex);var bytes=new UTF8Encoding(false,true).GetBytes(e.Value);row.Add(bytes.Length);foreach(byte b in bytes)row.Add(b);}
                        results.Add(row.ToArray());lineNumber+=consumed;
                    }
                    return results.ToArray();
                }
            """+Part("    private (string? Content, int NewLines, bool IsMalformed) ReadLogicalRecordSync(","    private static async ValueTask SkipByteOrderMarkAsync(")+
            Part("    private int SplitLine(","    private bool IsComment(ReadOnlySequence<byte>")+"}";
        var compilation=CSharpCompilation.Create("OriginalCsvReader_"+Guid.NewGuid().ToString("N"),[CSharpSyntaxTree.ParseText(source)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var stream=new MemoryStream();var emit=compilation.Emit(stream);
        Assert.True(emit.Success,string.Join("\n",emit.Diagnostics));stream.Position=0;
        var context=new AssemblyLoadContext("OriginalCsvReader",isCollectible:true);
        return context.LoadFromStream(stream).GetType("OriginalReader")!.GetMethod("Run")!.CreateDelegate<Func<char[],char,bool,int,int[][]>>();
    }
}
