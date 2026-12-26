using System.IO.Compression;
using System.Text.Json;

if (args.Length!=3) throw new ArgumentException("<original|csharp|native.dll> <label> <records.gz>");
using var stream=new GZipStream(File.Create(args[2]),CompressionLevel.SmallestSize);
var report=args[0] switch
{
    "original"=>CsvConversionProbe.Validate(CsvConversionProbe.Original,args[1],stream),
    "csharp"=>CsvConversionProbe.Validate(InterfaceConversions.Convert,args[1],stream),
    _=>CsvConversionProbe.Run(Path.GetFullPath(args[0]),args[1],stream)
};
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Report=report}));
