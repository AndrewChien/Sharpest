using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

if(args.Length==2&&args[0]=="guard")
{
    Console.WriteLine(JsonSerializer.Serialize(SinglePassRecordsProbe.Guards(args[1])));return;
}
if(args.Length==2&&args[0]=="aliases")
{
    Console.WriteLine(JsonSerializer.Serialize(SinglePassRecordsProbe.Aliases(args[1])));return;
}
if(args.Length==3&&args[0]=="invalid")
{
    SinglePassRecordsProbe.Invalid(args[1],int.Parse(args[2]));return;
}
if(args.Length==4&&args[0]=="legacy")
{
    using var file=File.Create(args[3]);
    using var compressed=new GZipStream(file,CompressionLevel.SmallestSize);
    Console.WriteLine(JsonSerializer.Serialize(Int32RecordsProbe.Run(args[1],args[2],compressed)));return;
}
if(args.Length!=3) throw new ArgumentException("<csharp|dll> <label> <records.gz>");
using var output=File.Create(args[2]);
using var records=new GZipStream(output,CompressionLevel.SmallestSize);
var report=args[0]=="csharp"?SinglePassRecordsProbe.Validate((nint pointer,int length,out int sum,out int count,out int error)=>
{
    var data=new byte[length];if(length>0) Marshal.Copy(pointer,data,0,length);
    return Sharpest.Records.Api.SummarizeOnce(data,out sum,out count,out error);
},args[1],records):SinglePassRecordsProbe.Run(args[0],args[1],records);
Console.WriteLine(JsonSerializer.Serialize(report));
