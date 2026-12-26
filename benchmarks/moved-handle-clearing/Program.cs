using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=2)throw new ArgumentException("<native.dll> <inputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Moved(Path.GetFullPath(args[0]),args[1])));

static partial class HeapObservation
{
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();
    public static object Moved(string path,string inputs)
    {
        var identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            var names=new[]{"array_swap","list_swap","array_control","list_control"};
            var kernels=names.Select(n=>Marshal.GetDelegateForFunctionPointer<BufferKernel>(NativeLibrary.GetExport(module,n))).ToArray();
            foreach(var kernel in kernels)_=kernel(0,0);
            var imports=Imports(module);object calibration;
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("IAT control failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using var reader=new BinaryReader(File.OpenRead(inputs));int count=reader.ReadInt32();var results=new List<object>();
            for(int index=0;index<count;index++)
            {
                int rounds=reader.ReadInt32(),seed=reader.ReadInt32();
                for(int kernel=0;kernel<kernels.Length;kernel++)
                {
                    using var observer=new Observer(module);int value=kernels[kernel](rounds,seed);
                    results.Add(new{Index=index,Kernel=names[kernel],Heap=observer.BufferResult(names[kernel],rounds,seed,value)});
                }
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidOperationException("Trailing inputs.");
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,Calibration=calibration,Results=results};
        }
        finally{NativeLibrary.Free(module);}
    }
}
