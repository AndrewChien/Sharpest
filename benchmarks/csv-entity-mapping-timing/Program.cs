using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

static class Program
{
    const int Batch=100000, Samples=12, Warmups=8;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Kernel(int count,int order);
    sealed record Case(string Export,int Count,int Order,int Expected,Kernel Call);
    static int Expected(int count)=>count switch{1=>11,7=>7777781,9=>777777781,_=>0};
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static long Run(Case item,int[] output)
    {
        long start=Stopwatch.GetTimestamp();
        for(int i=0;i<output.Length;i++)output[i]=item.Call(item.Count,item.Order);
        long ticks=Stopwatch.GetTimestamp()-start;
        foreach(int value in output)if(value!=item.Expected)throw new InvalidOperationException("Timed output mismatch");
        return ticks;
    }
    static void Main(string[] args)
    {
        if(args.Length!=5)throw new ArgumentException("<dll> <report.json> <outputs.bin.gz> <pair> <position>");
        string library=Path.GetFullPath(args[0]);nint module=NativeLibrary.Load(library);
        try
        {
            List<Case> cases=[];
            foreach(int count in new[]{0,1,7,9,10,17,257,4096})foreach(int order in new[]{0,1})foreach(string export in new[]{"buffer","direct_buffer"})
                cases.Add(new(export,count,order,Expected(count),Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,export))));
            int[] output=new int[Batch];List<long>[] timings=cases.Select(_=>new List<long>()).ToArray();
            foreach(var item in cases)for(int warm=0;warm<Warmups;warm++)Run(item,output);
            using(var file=File.Create(args[2]))using(var gzip=new GZipStream(file,CompressionLevel.SmallestSize))using(var writer=new BinaryWriter(gzip))
            {
                writer.Write(0x31545053);writer.Write(Batch);writer.Write(Samples);writer.Write(cases.Count);
                for(int round=0;round<Samples;round++)for(int slot=0;slot<cases.Count;slot++)
                {
                    int index=(round*13+slot)%cases.Count;long ticks=Run(cases[index],output);timings[index].Add(ticks);
                    writer.Write(index);writer.Write(round);writer.Write(ticks);writer.Write(MemoryMarshal.AsBytes(output.AsSpan()));
                }
            }
            var results=cases.Select((c,i)=>new{c.Export,c.Count,c.Order,c.Expected,Ticks=timings[i]}).ToArray();
            var report=new{Runtime=Environment.Version.ToString(),RuntimeOverrides=new[]{"DOTNET_TieredCompilation","DOTNET_TieredPGO","DOTNET_ReadyToRun"}.ToDictionary(n=>n,n=>Environment.GetEnvironmentVariable(n)),Pid=Environment.ProcessId,Pair=int.Parse(args[3]),Position=int.Parse(args[4]),
                Library=library,LibrarySha256=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(library))),
                Frequency=Stopwatch.Frequency,Batch,Samples,Warmups,LogicalProcessors=Environment.ProcessorCount,
                Outputs=Batch*Samples*cases.Count,OutputSha256=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(args[2]))),Results=results};
            File.WriteAllText(args[1],JsonSerializer.Serialize(report));
        }
        finally {NativeLibrary.Free(module);}
    }
}
