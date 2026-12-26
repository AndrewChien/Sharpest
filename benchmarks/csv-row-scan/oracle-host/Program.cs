using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sharpest.Compiler.Tests;

if(args.Length!=2)throw new ArgumentException("<datasets.json> <oracle.json>");
var source=JsonSerializer.Deserialize<List<Case>>(File.ReadAllText(args[0]))!;
var lazy=typeof(CsvFieldTests).GetField("Original",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
var original=(Delegate)lazy.GetType().GetProperty("Value")!.GetValue(lazy)!;
var codeFiles=new[]{"lib/Sharpest.Text/Utf16String.sp","modules/TinyCsvParser/CsvMappingError.sp",
    "modules/TinyCsvParser/CsvFieldRange.sp","modules/TinyCsvParser/CsvOptions.sp","modules/TinyCsvParser/CsvTokenizer.sp",
    "modules/TinyCsvParser/CsvBufferReader.sp","modules/TinyCsvParser/CsvRow.sp","benchmarks/csv-row-scan/Kernels.sp"};
const string support="""
    namespace Sharpest.CompilerServices {
        [System.AttributeUsage(System.AttributeTargets.Method)] public sealed class ReadOnlyReceiverAttribute:System.Attribute {}
    }
    public static class Adapter {
        public static int Run(char[] data,int mode,int delimiter,int quote,int escape,int skip,int comment,int ranges,int scratch,int saved)
            =>CsvRowScan.Scan(data,mode,delimiter,quote,escape,skip,comment,ranges,scratch,saved);
    }
    """;
var trees=codeFiles.Select(f=>CSharpSyntaxTree.ParseText(File.ReadAllText(f),path:f)).Append(CSharpSyntaxTree.ParseText(support));
var references=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p=>MetadataReference.CreateFromFile(p));
var compilation=CSharpCompilation.Create("CsvRowScanOracle_"+Guid.NewGuid().ToString("N"),trees,references,
    new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
using var stream=new MemoryStream();var emission=compilation.Emit(stream);
if(!emission.Success)throw new InvalidOperationException(string.Join("\n",emission.Diagnostics));
stream.Position=0;var context=new AssemblyLoadContext("CsvRowScanOracle",isCollectible:true);
var run=context.LoadFromStream(stream).GetType("Adapter")!.GetMethod("Run")!;
foreach(var item in CsvFieldTests.Cases())source.Add(new Case {
    Name="original-"+(string)item[0],Input=((string)item[1]).Select(c=>(int)c).ToArray(),Delimiter=(char)item[2],Quote=(char)item[3],
    Escape=(char)item[4],Skip=(bool)item[5],Comment=(int)item[6],Capacity=(int)item[7],Group="correctness"});
foreach(var c in source) {
    var input=c.Input.Select(v=>(char)v).ToArray();
    c.Rows=(int[][])original.DynamicInvoke(input,(char)c.Delimiter,(char)c.Quote,(char)c.Escape,c.Skip,c.Comment)!;
    int record=-2128831035,values=-2128831035;
    foreach(var row in c.Rows) {
        foreach(int value in row.Take(5))record=Mix(record,value);
        int at=5;
        for(int i=0;i<row[4]+2;i++){
            int length=row[at++];if(i<row[4]){c.SavedCapacity++;c.ScratchCapacity=Math.Max(c.ScratchCapacity,length);values=Mix(values,length);}
            for(int j=0;j<length;j++){int value=row[at++];if(i<row[4])values=Mix(values,value);}
        }
        if(at!=row.Length)throw new InvalidOperationException("Original row encoding differs");
    }
    c.Expected=Mix(record,values);
    foreach(int mode in new[]{0,1}){
        int actual=(int)run.Invoke(null,[input,mode,c.Delimiter,c.Quote,c.Escape,c.Skip?1:0,c.Comment,c.Capacity,c.ScratchCapacity,c.SavedCapacity])!;
        if(actual!=c.Expected)throw new InvalidOperationException($"C# scan differs from pinned original: {c.Name}/{mode}");
    }
    Console.WriteLine($"{c.Name}: rows={c.Rows.Length}, fields={c.SavedCapacity}, output={c.Expected}");
}
File.WriteAllText(args[1],JsonSerializer.Serialize(source,new JsonSerializerOptions{WriteIndented=true})+"\n");
static int Mix(int hash,int value)=>unchecked(hash*16777619^value);
sealed class Case {
    public required string Name{get;set;}public required int[] Input{get;set;}
    public int Delimiter{get;set;}public int Quote{get;set;}public int Escape{get;set;}
    public bool Skip{get;set;}public int Comment{get;set;}public int Capacity{get;set;}public required string Group{get;set;}
    public int[][] Rows{get;set;}=[];public int ScratchCapacity{get;set;}public int SavedCapacity{get;set;}public int Expected{get;set;}
}
