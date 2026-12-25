using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=6) throw new ArgumentException("costs|heap|memory binary|- implementation index input-directory output.json.gz");
var (mode,binary,implementation,index,inputDirectory,output)=(args[0],args[1],args[2],int.Parse(args[3]),args[4],args[5]);
if(!OperatingSystem.IsWindows()||RuntimeInformation.ProcessArchitecture!=Architecture.X64||!BitConverter.IsLittleEndian)
    throw new PlatformNotSupportedException("Windows x64 required.");
var metadata=new Dictionary<string,object?> {
    ["PrimaryBaseline"]="Rust",["FullAcceptance"]=false,["Mode"]=mode,["Implementation"]=implementation,
    ["ProcessIndex"]=index,["PID"]=Environment.ProcessId,["RecordedAt"]=DateTimeOffset.Now.ToString("o"),
    ["HostSHA256"]=RecordBench.Hash(typeof(RecordBench).Assembly.Location),
    ["BinarySHA256"]=binary=="-"?null:RecordBench.Hash(binary),
    ["HostRuntime"]=RuntimeInformation.FrameworkDescription,["HostArchitecture"]="X64",
    ["ServerGC"]=System.Runtime.GCSettings.IsServerGC,
    ["RuntimeOverrides"]=Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
        .Where(e=>e.Key.ToString()!.StartsWith("DOTNET_",StringComparison.OrdinalIgnoreCase)||
                  e.Key.ToString()!.StartsWith("COMPlus_",StringComparison.OrdinalIgnoreCase))
        .ToDictionary(e=>e.Key.ToString()!,e=>e.Value!.ToString()!)
};
switch(mode)
{
    case "costs":
        metadata["WarmupsPerCase"]=10;metadata["SamplesPerCase"]=12;
        metadata["StopwatchFrequency"]=Stopwatch.Frequency;
        metadata["StopwatchIsHighResolution"]=Stopwatch.IsHighResolution;
        metadata["Samples"]=RecordBench.Timing(binary,inputDirectory,index);
        break;
    case "heap": metadata["Rows"]=RecordBench.Heap(binary,inputDirectory);break;
    case "memory": metadata["Observation"]=RecordBench.Memory(binary,inputDirectory);break;
    default:throw new ArgumentException("Unknown mode.");
}
metadata["CompletedAt"]=DateTimeOffset.Now.ToString("o");
using var file=new FileStream(output,FileMode.CreateNew);
using var gzip=new GZipStream(file,CompressionLevel.Optimal);
JsonSerializer.Serialize(gzip,metadata);

static class RecordBench
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int Kernel(nint data,int length,int part);
    public sealed record Input(string Name,int Records,int Calls,string SHA256,int[] Expected);
    public sealed record Sample(string Name,int Index,int Calls,long ElapsedTicks,string OutputsLittleEndianBase64,
        long ManagedAllocatedBytes,int[] ManagedCollections);
    public static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static Input[] Inputs(string directory)=>JsonSerializer.Deserialize<Input[]>(File.ReadAllText(Path.Combine(directory,"manifest.json")))!;
    private static Kernel Load(nint module)=>Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,"summarize"));
    private static byte[] Read(string directory,Input input)
    {
        byte[] bytes=File.ReadAllBytes(Path.Combine(directory,input.Name+".tsv"));
        if(Convert.ToHexString(SHA256.HashData(bytes))!=input.SHA256) throw new InvalidOperationException("Input bytes changed.");
        return bytes;
    }
    private static void Check(int[] values,int[] expected)
    {
        for(int i=0;i<values.Length;i++)
            if(values[i]!=expected[i%4]) throw new InvalidOperationException("Record result differs.");
    }
    public static List<Sample> Timing(string binary,string directory,int process)
    {
        var inputs=Inputs(directory).Where(c=>c.Name!="memory").ToArray();
        var buffers=inputs.Select(c=>Read(directory,c)).ToArray();
        var pins=buffers.Select(bytes=>GCHandle.Alloc(bytes,GCHandleType.Pinned)).ToArray();
        nint module=NativeLibrary.Load(binary);
        try
        {
            var kernel=Load(module);
            var pointers=pins.Select((pin,i)=>buffers[i].Length==0?0:pin.AddrOfPinnedObject()).ToArray();
            var outputs=inputs.Select(c=>new int[4*c.Calls]).ToArray();
            foreach(int i in Enumerable.Range(0,inputs.Length))
            for(int warmup=0;warmup<10;warmup++)
            {
                var values=new int[4];
                for(int part=0;part<4;part++) values[part]=kernel(pointers[i],buffers[i].Length,part);
                Check(values,inputs[i].Expected);
            }
            var result=new List<Sample>();
            var random=new Random(412913+process);
            for(int sample=0;sample<12;sample++)
            foreach(int i in Enumerable.Range(0,inputs.Length).OrderBy(_=>random.Next()))
            {
                var values=outputs[i];nint pointer=pointers[i];int length=buffers[i].Length;
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                for(int at=0;at<values.Length;at+=4)
                {
                    values[at]=kernel(pointer,length,0);values[at+1]=kernel(pointer,length,1);
                    values[at+2]=kernel(pointer,length,2);values[at+3]=kernel(pointer,length,3);
                }
                long elapsed=Stopwatch.GetTimestamp()-start;
                allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                int[] collections=[GC.CollectionCount(0)-g0,GC.CollectionCount(1)-g1,GC.CollectionCount(2)-g2];
                Check(values,inputs[i].Expected);
                var raw=new byte[values.Length*4];Buffer.BlockCopy(values,0,raw,0,raw.Length);
                result.Add(new(inputs[i].Name,sample,inputs[i].Calls,elapsed,Convert.ToBase64String(raw),allocated,collections));
            }
            for(int i=0;i<inputs.Length;i++)
                if(Convert.ToHexString(SHA256.HashData(buffers[i]))!=inputs[i].SHA256) throw new InvalidOperationException("Input was modified.");
            return result;
        }
        finally {foreach(var pin in pins) pin.Free();NativeLibrary.Free(module);}
    }
    public static List<object> Heap(string binary,string directory)
    {
        var rows=new List<object>();
        foreach(var input in Inputs(directory))
        {
            byte[] data=Read(directory,input);var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
            try
            {
                var actual=HeapObservation.Records(binary,data.Length==0?0:pin.AddrOfPinnedObject(),data.Length);
                Check(actual.Values,input.Expected);
                if(Convert.ToHexString(SHA256.HashData(data))!=input.SHA256) throw new InvalidOperationException("Heap input changed.");
                rows.Add(new {input.Name,Length=data.Length,input.SHA256,Result=actual});
            }
            finally {pin.Free();}
        }
        return rows;
    }
    [StructLayout(LayoutKind.Sequential)] private struct MemoryCounters
    {
        public uint Bytes,PageFaults;
        public nuint PeakWorkingSet,WorkingSet,PeakPagedPool,PagedPool,PeakNonPagedPool,NonPagedPool,Pagefile,PeakPagefile,PrivateUsage;
    }
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool K32GetProcessMemoryInfo(nint process,ref MemoryCounters counters,uint bytes);
    public sealed record Snapshot(string Stage,long WorkingSet,long PeakWorkingSet,long PrivateBytes,long PeakPrivateCommit);
    public static object Memory(string binary,string directory)
    {
        var input=Inputs(directory).Single(c=>c.Name=="memory");
        using var process=Process.GetCurrentProcess();var snapshots=new List<Snapshot>();
        Capture("probe");snapshots.Clear();Capture("BeforeRead");
        byte[] data=Read(directory,input);var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
        nint module=0;
        try
        {
            nint pointer=pin.AddrOfPinnedObject();Capture("AfterReadAndPin");
            if(binary!="-") module=NativeLibrary.Load(binary);
            Kernel? kernel=module==0?null:Load(module);Capture("AfterLoad");
            int[]? warmup=kernel is null?null:new int[4],actual=kernel is null?null:new int[4];
            if(kernel is not null)
            {
                for(int part=0;part<4;part++) warmup![part]=kernel(pointer,data.Length,part);
                Check(warmup!,input.Expected);
            }
            Capture("AfterWarmup");
            if(kernel is not null)
            {
                for(int part=0;part<4;part++) actual![part]=kernel(pointer,data.Length,part);
                Check(actual!,input.Expected);
            }
            Capture("AfterWork");
            if(Convert.ToHexString(SHA256.HashData(data))!=input.SHA256) throw new InvalidOperationException("Memory input changed.");
            GC.KeepAlive(data);
            return new {input.Name,Length=data.Length,input.SHA256,Warmups=1,WarmupValues=warmup,Values=actual,Snapshots=snapshots};
        }
        finally {pin.Free();if(module!=0) NativeLibrary.Free(module);}
        void Capture(string stage)
        {
            var counters=new MemoryCounters{Bytes=(uint)Marshal.SizeOf<MemoryCounters>()};
            if(!K32GetProcessMemoryInfo(process.Handle,ref counters,counters.Bytes)) throw new InvalidOperationException("Process memory query failed.");
            snapshots.Add(new(stage,checked((long)counters.WorkingSet),checked((long)counters.PeakWorkingSet),
                checked((long)counters.PrivateUsage),checked((long)counters.PeakPagefile)));
        }
    }
}
