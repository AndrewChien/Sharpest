using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

if(args.Length==2&&args[0]=="guard")
{
    Console.WriteLine(JsonSerializer.Serialize(FastenshteinProbe.Guards(args[1])));return;
}
if(args.Length==2&&args[0]=="aliases")
{
    Console.WriteLine(JsonSerializer.Serialize(FastenshteinProbe.Aliases(args[1])));return;
}
if(args.Length==3&&args[0]=="invalid")
{
    FastenshteinProbe.Invalid(args[1],int.Parse(args[2]));return;
}
if(args.Length!=3) throw new ArgumentException("<csharp|dll> <label> <records.gz>");
using var output=File.Create(args[2]);
using var records=new GZipStream(output,CompressionLevel.SmallestSize);
var report=args[0]=="csharp"?FastenshteinProbe.Validate((a,n,b,m)=>
    Fastenshtein.Levenshtein.Distance(n==0?"":Marshal.PtrToStringUni(a,n)!,m==0?"":Marshal.PtrToStringUni(b,m)!),args[1],records):
    FastenshteinProbe.Run(args[0],args[1],records);
Console.WriteLine(JsonSerializer.Serialize(report));
