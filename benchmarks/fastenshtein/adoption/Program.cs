using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

if(args.Length!=7) throw new ArgumentException("<profile> <sharpest.dll> <rust.dll> <inputs.bin> <index> <load-order> <output.bin>");
Adoption.Run(args);

internal sealed record Module(string Name,ulong Base,ulong Export,string Path);
internal sealed record Metadata(string Profile,string Carrier,int ProcessIndex,int LoadOrder,int PID,uint TID,
    long ProcessCreationFileTime,long Frequency,long StartQpc,string Host,string Runtime,bool DynamicCode,bool ServerGC,
    string LatencyMode,int Warmups,int Samples,Module[] Modules,ulong NativeBatchEntry,ulong ManagedBatchEntry,
    long WarmupManagedAllocatedBytes,int[] WarmupCollections,long WarmupGCPause100ns,Dictionary<string,string> RuntimeOverrides);
[JsonSerializable(typeof(Metadata))]
internal partial class EvidenceJson : JsonSerializerContext { }

internal static unsafe class Adoption
{
    private const int Warmups=2000;
    private sealed record Input(string First,string Second,int Calls,int Expected);
    private static Input[] ReadInputs(string path)
    {
        using var reader=new BinaryReader(File.OpenRead(path));
        int count=reader.ReadInt32();if(count!=20) throw new InvalidDataException("Expected twenty cases.");
        string Units()
        {
            int n=reader.ReadInt32();char[] values=new char[n];
            for(int i=0;i<n;i++) values[i]=(char)reader.ReadUInt16();
            return new string(values);
        }
        var result=new Input[count];
        for(int i=0;i<count;i++) result[i]=new(Units(),Units(),reader.ReadInt32(),reader.ReadInt32());
        if(reader.BaseStream.Position!=reader.BaseStream.Length) throw new InvalidDataException("Trailing input.");
        return result;
    }
    public static void Run(string[] args)
    {
        string profile=args[0];int index=int.Parse(args[4]),order=int.Parse(args[5]);
        bool dynamicCode=RuntimeFeature.IsDynamicCodeSupported;
        if((profile=="aot")==dynamicCode) throw new InvalidOperationException("Wrong runtime carrier.");
        var inputs=ReadInputs(args[3]);var modules=new nint[2];
        var firstPins=inputs.Select(i=>GCHandle.Alloc(i.First,GCHandleType.Pinned)).ToArray();
        var secondPins=inputs.Select(i=>GCHandle.Alloc(i.Second,GCHandleType.Pinned)).ToArray();
        try
        {
            string[] names=["Sharpest","Rust"],paths=[Path.GetFullPath(args[1]),Path.GetFullPath(args[2])];
            foreach(int i in order==0?new[]{0,1}:new[]{1,0}) modules[i]=NativeLibrary.Load(paths[i]);
            nint[] kernels=modules.Select(m=>NativeLibrary.GetExport(m,"distance")).ToArray();
            nint[] a=firstPins.Select((p,i)=>inputs[i].First.Length==0?0:p.AddrOfPinnedObject()).ToArray();
            nint[] b=secondPins.Select((p,i)=>inputs[i].Second.Length==0?0:p.AddrOfPinnedObject()).ToArray();
            var outputs=inputs.Select(c=>new int[c.Calls]).ToArray();
            var probe=new int[Warmups];
            _=ThreadCpu();_=ProcessCpu(out _);_=GetCurrentProcessorNumber();_=GC.GetAllocatedBytesForCurrentThread();_=GC.GetTotalPauseDuration();
            long warmupPause=GC.GetTotalPauseDuration().Ticks;
            long warmupAllocated=GC.GetAllocatedBytesForCurrentThread();
            int[] warmupGc=[GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)];
            for(int c=0;c<inputs.Length;c++)
            for(int side=0;side<3;side++)
            {
                Execute(side,kernels,a[c],b[c],inputs[c],probe);
                Check(probe,inputs[c].Expected);
            }
            warmupAllocated=GC.GetAllocatedBytesForCurrentThread()-warmupAllocated;
            for(int g=0;g<3;g++) warmupGc[g]=GC.CollectionCount(g)-warmupGc[g];
            warmupPause=GC.GetTotalPauseDuration().Ticks-warmupPause;
            var moduleInfo=new Module[2];
            for(int i=0;i<2;i++)
            {
                var name=new StringBuilder(32768);
                if(GetModuleFileNameW(modules[i],name,name.Capacity)==0) throw new InvalidOperationException("Module path query failed.");
                moduleInfo[i]=new(names[i],(ulong)modules[i],(ulong)kernels[i],name.ToString());
            }
            var overrides=Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                .Where(e=>e.Key.ToString()!.StartsWith("DOTNET_",StringComparison.OrdinalIgnoreCase)||e.Key.ToString()!.StartsWith("COMPlus_",StringComparison.OrdinalIgnoreCase))
                .ToDictionary(e=>e.Key.ToString()!,e=>e.Value!.ToString()!);
            using var writer=new BinaryWriter(new FileStream(args[6],FileMode.CreateNew),Encoding.UTF8);
            writer.Write(Encoding.ASCII.GetBytes("SPADOPT1"));
            byte[] metadata=JsonSerializer.SerializeToUtf8Bytes(new Metadata(profile,dynamicCode?"JIT":"NativeAOT",index,order,
                Environment.ProcessId,GetCurrentThreadId(),Creation(),Stopwatch.Frequency,Stopwatch.GetTimestamp(),
                Environment.ProcessPath!,RuntimeInformation.FrameworkDescription,dynamicCode,System.Runtime.GCSettings.IsServerGC,
                System.Runtime.GCSettings.LatencyMode.ToString(),Warmups,12,moduleInfo,
                (ulong)(delegate* managed<nint,nint,nint,Input,int[],void>)&BatchNative,
                (ulong)(delegate* managed<Input,int[],void>)&BatchManaged,warmupAllocated,warmupGc,warmupPause,overrides),EvidenceJson.Default.Metadata);
            writer.Write(metadata.Length);writer.Write(metadata);
            uint state=0x5EED7811u+(uint)index;int rows=0;
            for(int sample=0;sample<12;sample++)
            foreach(int c in Shuffle(20,ref state))
            foreach(int side in Shuffle(3,ref state))
            {
                var input=inputs[c];var destination=outputs[c];
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                long pause=GC.GetTotalPauseDuration().Ticks;
                long allocated=GC.GetAllocatedBytesForCurrentThread(),processStart=ProcessCpu(out _),threadStart=ThreadCpu();
                uint cpuStart=GetCurrentProcessorNumber();long start=Stopwatch.GetTimestamp();
                Execute(side,kernels,a[c],b[c],input,destination);
                long end=Stopwatch.GetTimestamp();uint cpuEnd=GetCurrentProcessorNumber();
                long threadCpu=ThreadCpu()-threadStart,processCpu=ProcessCpu(out _)-processStart;
                allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                int d0=GC.CollectionCount(0)-g0,d1=GC.CollectionCount(1)-g1,d2=GC.CollectionCount(2)-g2;
                pause=GC.GetTotalPauseDuration().Ticks-pause;
                Check(destination,input.Expected);
                writer.Write(c);writer.Write(sample);writer.Write(side);writer.Write(destination.Length);
                writer.Write(start);writer.Write(end);writer.Write(threadCpu);writer.Write(processCpu);
                writer.Write(cpuStart);writer.Write(cpuEnd);writer.Write(allocated);writer.Write(d0);writer.Write(d1);writer.Write(d2);
                writer.Write(pause);
                writer.Write(MemoryMarshal.AsBytes(destination.AsSpan()));rows++;
            }
            writer.Write(Encoding.ASCII.GetBytes("SPADPEND"));writer.Write(rows);writer.Write(Stopwatch.GetTimestamp());
            var again=ReadInputs(args[3]);
            for(int c=0;c<20;c++) if(inputs[c]!=again[c]) throw new InvalidOperationException("Input changed.");
        }
        finally
        {
            foreach(var pin in firstPins) pin.Free();foreach(var pin in secondPins) pin.Free();
            foreach(nint module in modules) if(module!=0) NativeLibrary.Free(module);
        }
    }
    private static void Execute(int side,nint[] kernels,nint a,nint b,Input input,int[] output)
    {
        if(side==2) BatchManaged(input,output);
        else BatchNative(kernels[side],a,b,input,output);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BatchNative(nint address,nint a,nint b,Input input,int[] output)
    {
        var kernel=(delegate* unmanaged[Cdecl]<nint,int,nint,int,int>)address;
        for(int i=0;i<output.Length;i++) output[i]=kernel(a,input.First.Length,b,input.Second.Length);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BatchManaged(Input input,int[] output)
    {
        for(int i=0;i<output.Length;i++) output[i]=Fastenshtein.Levenshtein.Distance(input.First,input.Second);
    }
    private static void Check(int[] values,int expected)
    {
        foreach(int value in values) if(value!=expected) throw new InvalidOperationException("Wrong scalar output.");
    }
    private static int[] Shuffle(int count,ref uint state)
    {
        int[] values=Enumerable.Range(0,count).ToArray();
        for(int i=count-1;i>0;i--)
        {
            state=unchecked(state*1664525u+1013904223u);int j=(int)(state%(uint)(i+1));
            (values[i],values[j])=(values[j],values[i]);
        }
        return values;
    }
    private static long ThreadCpu()
    {
        if(!GetThreadTimes(GetCurrentThread(),out _,out _,out long kernel,out long user)) throw new InvalidOperationException("Thread CPU query failed.");
        return kernel+user;
    }
    private static long ProcessCpu(out long creation)
    {
        if(!GetProcessTimes(GetCurrentProcess(),out creation,out _,out long kernel,out long user)) throw new InvalidOperationException("Process CPU query failed.");
        return kernel+user;
    }
    private static long Creation() {_=ProcessCpu(out long creation);return creation;}
    [DllImport("kernel32.dll")] private static extern nint GetCurrentProcess();
    [DllImport("kernel32.dll")] private static extern nint GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessorNumber();
    [DllImport("kernel32.dll")] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(nint thread,out long creation,out long exit,out long kernel,out long user);
    [DllImport("kernel32.dll")] [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(nint process,out long creation,out long exit,out long kernel,out long user);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern uint GetModuleFileNameW(nint module,StringBuilder path,int count);
}
