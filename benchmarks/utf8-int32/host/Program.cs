using System.IO.Compression;
using System.Text.Json;

if (args.Length!=3) throw new ArgumentException("<csharp|dll-path> <label> <records.gz>");
using var file=File.Create(args[2]);
using var records=new GZipStream(file,CompressionLevel.SmallestSize);
var report=args[0]=="csharp"
    ? Utf8Int32Probe.Validate(Sharpest.Int32Parsing.Kernels.Packed,Sharpest.Int32Parsing.Kernels.Zeros,args[1],records)
    : Utf8Int32Probe.Run(Path.GetFullPath(args[0]),args[1],records);
Console.WriteLine(JsonSerializer.Serialize(report));
