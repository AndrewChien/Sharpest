using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=3)throw new ArgumentException("<native.dll> <inputs.bin> <new-outputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Instances(Path.GetFullPath(args[0]),args[1],args[2])));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Scalar(int a,int b,int flag);
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();

    public static object Instances(string path,string inputs,string outputs)
    {
        var identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            var names=new[]{"choose","swapped","pack","owned"};
            var kernels=names.Select(n=>Marshal.GetDelegateForFunctionPointer<Scalar>(NativeLibrary.GetExport(module,n))).ToArray();
            var buffers=new[]{"buffer","direct"}.Select(n=>Marshal.GetDelegateForFunctionPointer<BufferKernel>(NativeLibrary.GetExport(module,n))).ToArray();
            foreach(var kernel in kernels)_=kernel(0,0,0);
            foreach(var kernel in buffers)_=kernel(0,0);
            object calibration;
            var imports=Imports(module);
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0 || release(heap,0,block)==0)throw new InvalidOperationException("IAT control failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using var reader=new BinaryReader(File.OpenRead(inputs));
            using var writer=new BinaryWriter(new FileStream(outputs,FileMode.CreateNew));
            var observations=new List<object>();
            int count=reader.ReadInt32();
            for(int index=0;index<count;index++)
            {
                int a=reader.ReadInt32(),b=reader.ReadInt32(),flag=reader.ReadInt32();
                for(int kernel=0;kernel<kernels.Length;kernel++)
                {
                    int actual=kernels[kernel](a,b,flag);writer.Write(actual);
                    if(index<16 || index%4096==0)
                    {
                        using var observer=new Observer(module);
                        int observed=kernels[kernel](a,b,flag);
                        if(actual!=observed)throw new InvalidOperationException("Observed output differs.");
                        observations.Add(new{Index=index,Kernel=names[kernel],Heap=observer.BufferResult(names[kernel],a,flag,observed)});
                    }
                }
            }
            int bufferCount=reader.ReadInt32();var bufferResults=new List<object>();
            for(int index=0;index<bufferCount;index++)
            {
                int length=reader.ReadInt32(),seed=reader.ReadInt32();
                for(int kernel=0;kernel<buffers.Length;kernel++)
                {
                    using var observer=new Observer(module);
                    int actual=buffers[kernel](length,seed);writer.Write(actual);
                    bufferResults.Add(new{Index=index,Kernel=kernel==0?"buffer":"direct",Length=length,Seed=seed,
                        Heap=observer.BufferResult(kernel==0?"buffer":"direct",length,seed,actual)});
                }
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidOperationException("Trailing input.");
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())
                throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,
                Calibration=calibration,ScalarCases=count,BufferCases=bufferCount,Observations=observations,Buffers=bufferResults};
        }
        finally{NativeLibrary.Free(module);}
    }
}
