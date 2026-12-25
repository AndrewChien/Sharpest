using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;

if(args.Length==2&&args[0]=="guard")
{
    Console.WriteLine(JsonSerializer.Serialize(GuardProbe.Run(args[1])));
    return;
}
if(args.Length!=3) throw new ArgumentException("<csharp|dll-path> <label> <records.gz>");
using var output=File.Create(args[2]);
using var records=new GZipStream(output,CompressionLevel.SmallestSize);
var report=args[0]=="csharp"?Int32RecordsProbe.Validate((pointer,length,part)=>
{
    var data=new byte[length];if(length>0) Marshal.Copy(pointer,data,0,length);
    return Sharpest.Records.Api.Summarize(data,part);
},args[1],records):Int32RecordsProbe.Run(args[0],args[1],records);
Console.WriteLine(JsonSerializer.Serialize(report));
