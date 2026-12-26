using System.Text.Json;

if(args.Length!=1) throw new ArgumentException("<native.dll>");
var path=Path.GetFullPath(args[0]);
var results=new List<JsonElement>();
foreach(var export in new[]{"run","grow","buffer"})
foreach(int count in new[]{0,1,2,3,7,17,257,4096})
foreach(int seed in new[]{0,7,int.MinValue,int.MaxValue})
{
    var report=JsonSerializer.SerializeToElement(HeapObservation.RunBuffer(path,export,count,seed));
    int expected=seed;
    unchecked
    {
        if(export=="buffer") for(int i=0;i<count;i++) expected=expected*17+(byte)(seed+i);
        else
        {
            for(int i=0;i<count;i++) expected=expected*31+i;
            for(int i=0;i<count;i++) expected=expected*17+1;
            expected+=count;
        }
    }
    int allocations=export=="buffer" && count!=0?1:0;
    if(report.GetProperty("Output").GetInt32()!=expected ||
        report.GetProperty("Allocations").GetInt32()!=allocations ||
        report.GetProperty("Frees").GetInt32()!=allocations ||
        report.GetProperty("Reallocations").GetInt32()!=0 ||
        report.GetProperty("TotalRequestedBytes").GetInt64()!=(allocations==0?0:count))
        throw new InvalidOperationException($"Unexpected output or heap trace: {report}");
    results.Add(report);
}
Console.WriteLine(JsonSerializer.Serialize(new{Runtime=Environment.Version.ToString(),Library=path,Results=results}));
