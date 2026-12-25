using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

if(args.Length!=6 && !(args.Length==7 && args[6]=="--single-pass"))
    throw new ArgumentException("sharpest.dll rust.dll inputs.bin process-index load-order output.bin [--single-pass]");
PairHarness.Run(args[0],args[1],args[2],int.Parse(args[3]),int.Parse(args[4]),args[5],args.Length==7);

static unsafe class PairHarness
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(nint data,int length,int part);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int OnceKernel(nint data,int length,out int sum,out int count,out int error);
    private sealed record Input(byte[] Data,int Calls,int[] Expected);
    private sealed record Module(string Name,ulong Base,ulong Export,string Path);
    private sealed record Loop(string Mode,ulong Entry);
    private static Input[] ReadInputs(string path)
    {
        using var reader=new BinaryReader(File.OpenRead(path),Encoding.UTF8);
        int count=reader.ReadInt32();if(count!=19) throw new InvalidDataException("Expected nineteen cases.");
        var result=new Input[count];
        for(int i=0;i<count;i++)
        {
            int length=reader.ReadInt32(),calls=reader.ReadInt32();
            int[] expected=[reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32()];
            byte[] data=reader.ReadBytes(length);if(data.Length!=length) throw new EndOfStreamException();
            result[i]=new(data,calls,expected);
        }
        if(reader.BaseStream.Position!=reader.BaseStream.Length) throw new InvalidDataException("Trailing input bytes.");
        return result;
    }
    public static void Run(string sharpest,string rust,string inputFile,int index,int loadOrder,string output,bool once)
    {
        var inputs=ReadInputs(inputFile);var modules=new nint[2];
        var pins=inputs.Select(i=>GCHandle.Alloc(i.Data,GCHandleType.Pinned)).ToArray();
        try
        {
            string[] names=["Sharpest","Rust"],paths=[Path.GetFullPath(sharpest),Path.GetFullPath(rust)];
            foreach(int i in loadOrder==0?new[]{0,1}:new[]{1,0}) modules[i]=NativeLibrary.Load(paths[i]);
            nint[] exports=modules.Select(m=>NativeLibrary.GetExport(m,once?"summarize_once":"summarize")).ToArray();
            Delegate[] kernels=exports.Select(p=>once?(Delegate)Marshal.GetDelegateForFunctionPointer<OnceKernel>(p):Marshal.GetDelegateForFunctionPointer<Kernel>(p)).ToArray();
            var pointers=pins.Select((p,i)=>inputs[i].Data.Length==0?0:p.AddrOfPinnedObject()).ToArray();
            var values=inputs.Select(i=>new int[i.Calls*4]).ToArray();
            var metadata=new List<Module>();
            for(int i=0;i<2;i++)
            {
                var buffer=new StringBuilder(32768);
                if(GetModuleFileNameW(modules[i],buffer,buffer.Capacity)==0) throw new InvalidOperationException("Module path query failed.");
                metadata.Add(new(names[i],(ulong)modules[i],(ulong)exports[i],buffer.ToString()));
            }
            var loops=new List<Loop>();
            string[] loopNames=once?[nameof(BatchOnceDelegate),nameof(BatchOncePointer)]:[nameof(BatchDelegate),nameof(BatchPointer)];
            foreach(string name in loopNames)
            {
                var method=typeof(PairHarness).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)!;
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
                loops.Add(new(name==loopNames[0]?"delegate":"calli",(ulong)method.MethodHandle.GetFunctionPointer()));
            }
            for(int c=0;c<inputs.Length;c++)
            for(int mode=0;mode<2;mode++)
            for(int impl=0;impl<2;impl++)
            for(int warmup=0;warmup<10;warmup++)
            {
                int[] probe=new int[4];
                Execute(mode,once,kernels[impl],exports[impl],pointers[c],inputs[c].Data.Length,probe);
                Check(probe,inputs[c].Expected);
            }
            _=ThreadCpu();_=ProcessCpu(out _);_=GetCurrentProcessorNumber();_=GC.GetAllocatedBytesForCurrentThread();
            using var writer=new BinaryWriter(new FileStream(output,FileMode.CreateNew),Encoding.UTF8);
            writer.Write(Encoding.ASCII.GetBytes("SPPAIR01"));
            byte[] header=JsonSerializer.SerializeToUtf8Bytes(new {
                Carrier="DotNet",ProcessIndex=index,LoadOrder=loadOrder,PID=Environment.ProcessId,TID=GetCurrentThreadId(),
                ProcessCreationFileTime=Creation(),Frequency=Stopwatch.Frequency,StartQpc=Stopwatch.GetTimestamp(),
                Host=typeof(PairHarness).Assembly.Location,Runtime=RuntimeInformation.FrameworkDescription,
                ServerGC=System.Runtime.GCSettings.IsServerGC,Warmups=10,Samples=12,CallsScale=2,Interface=once?"once":"legacy",
                Modules=metadata,Loops=loops,
                RuntimeOverrides=Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
                    .Where(e=>e.Key.ToString()!.StartsWith("DOTNET_",StringComparison.OrdinalIgnoreCase)||e.Key.ToString()!.StartsWith("COMPlus_",StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(e=>e.Key.ToString()!,e=>e.Value!.ToString()!)
            });
            writer.Write(header.Length);writer.Write(header);
            uint state=0x5EED7811u+(uint)index;int rows=0;
            for(int sample=0;sample<12;sample++)
            foreach(int c in Shuffle(inputs.Length,ref state))
            foreach(int operation in Shuffle(4,ref state))
            {
                int mode=operation/2,impl=operation%2;var destination=values[c];
                int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
                long allocated=GC.GetAllocatedBytesForCurrentThread(),processStart=ProcessCpu(out _),threadStart=ThreadCpu();
                uint cpuStart=GetCurrentProcessorNumber();long start=Stopwatch.GetTimestamp();
                Execute(mode,once,kernels[impl],exports[impl],pointers[c],inputs[c].Data.Length,destination);
                long elapsed=Stopwatch.GetTimestamp()-start;uint cpuEnd=GetCurrentProcessorNumber();
                long threadCpu=ThreadCpu()-threadStart,processCpu=ProcessCpu(out _)-processStart;
                allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                int d0=GC.CollectionCount(0)-g0,d1=GC.CollectionCount(1)-g1,d2=GC.CollectionCount(2)-g2;
                Check(destination,inputs[c].Expected);
                writer.Write(c);writer.Write(sample);writer.Write(mode);writer.Write(impl);
                writer.Write(elapsed);writer.Write(threadCpu);writer.Write(processCpu);writer.Write(cpuStart);writer.Write(cpuEnd);
                writer.Write(allocated);writer.Write(d0);writer.Write(d1);writer.Write(d2);writer.Write(destination.Length);
                writer.Write(MemoryMarshal.AsBytes(destination.AsSpan()));rows++;
            }
            writer.Write(Encoding.ASCII.GetBytes("SPEND001"));writer.Write(rows);writer.Write(Stopwatch.GetTimestamp());
            var reread=ReadInputs(inputFile);
            for(int c=0;c<inputs.Length;c++)
                if(!inputs[c].Data.AsSpan().SequenceEqual(reread[c].Data)) throw new InvalidOperationException("Input changed.");
        }
        finally {foreach(var pin in pins) pin.Free();foreach(nint module in modules) if(module!=0) NativeLibrary.Free(module);}
    }
    private static void Execute(int mode,bool once,Delegate kernel,nint address,nint data,int length,int[] values)
    {
        if(once)
        {
            if(mode==0) BatchOnceDelegate((OnceKernel)kernel,data,length,values);
            else BatchOncePointer((delegate* unmanaged[Cdecl]<nint,int,int*,int*,int*,int>)address,data,length,values);
        }
        else if(mode==0) BatchDelegate((Kernel)kernel,data,length,values);
        else BatchPointer((delegate* unmanaged[Cdecl]<nint,int,int,int>)address,data,length,values);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BatchOnceDelegate(OnceKernel kernel,nint data,int length,int[] values)
    {
        for(int i=0;i<values.Length;i+=4)
            values[i]=kernel(data,length,out values[i+1],out values[i+2],out values[i+3]);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BatchOncePointer(delegate* unmanaged[Cdecl]<nint,int,int*,int*,int*,int> kernel,nint data,int length,int[] values)
    {
        fixed(int* output=values)
            for(int i=0;i<values.Length;i+=4)
                output[i]=kernel(data,length,output+i+1,output+i+2,output+i+3);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BatchDelegate(Kernel kernel,nint data,int length,int[] values)
    {
        for(int i=0;i<values.Length;i+=4)
        {
            values[i]=kernel(data,length,0);values[i+1]=kernel(data,length,1);
            values[i+2]=kernel(data,length,2);values[i+3]=kernel(data,length,3);
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BatchPointer(delegate* unmanaged[Cdecl]<nint,int,int,int> kernel,nint data,int length,int[] values)
    {
        for(int i=0;i<values.Length;i+=4)
        {
            values[i]=kernel(data,length,0);values[i+1]=kernel(data,length,1);
            values[i+2]=kernel(data,length,2);values[i+3]=kernel(data,length,3);
        }
    }
    private static void Check(int[] values,int[] expected)
    {
        for(int i=0;i<values.Length;i++) if(values[i]!=expected[i%4]) throw new InvalidOperationException("Output differs.");
    }
    private static int[] Shuffle(int count,ref uint state)
    {
        int[] result=Enumerable.Range(0,count).ToArray();
        for(int i=count-1;i>0;i--)
        {
            state=unchecked(state*1664525u+1013904223u);int j=(int)(state%(uint)(i+1));
            (result[i],result[j])=(result[j],result[i]);
        }
        return result;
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
    private static long Creation() {_=ProcessCpu(out long value);return value;}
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
