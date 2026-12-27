using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=3)throw new ArgumentException("<native.dll> <inputs.bin> <new-outputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Loops(Path.GetFullPath(args[0]),args[1],args[2])));

static partial class HeapObservation
{
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();

    public static object Loops(string path,string inputs,string outputs)
    {
        string identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            string[] names=["ints","ints_loop","bytes","bytes_loop","chars","chars_loop","pairs","pairs_loop","clear","clear_loop","nullable","nullable_loop","tiny","tiny_loop","padded","padded_loop","nested","nested_loop","wide","wide_loop"];
            var kernels=names.Select(n=>Marshal.GetDelegateForFunctionPointer<BufferKernel>(NativeLibrary.GetExport(module,n))).ToArray();
            foreach(var kernel in kernels)_=kernel(0,0);
            object calibration;
            var imports=Imports(module);
            using(var observer=new Observer(module))
            {
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("IAT control failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using var reader=new BinaryReader(File.OpenRead(inputs));
            using var writer=new BinaryWriter(new FileStream(outputs,FileMode.CreateNew));
            int count=reader.ReadInt32();var rows=new List<object>();
            for(int index=0;index<count;index++)
            {
                int length=reader.ReadInt32(),seed=reader.ReadInt32();
                for(int kernel=0;kernel<kernels.Length;kernel++)
                {
                    using var observer=new Observer(module);
                    int actual=kernels[kernel](length,seed);writer.Write(actual);
                    rows.Add(new{Index=index,Kernel=names[kernel],Length=length,Seed=seed,
                        Heap=observer.BufferResult(names[kernel],length,seed,actual)});
                }
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidOperationException("Trailing input.");
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())
                throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,
                Calibration=calibration,Cases=count,Rows=rows};
        }
        finally{NativeLibrary.Free(module);}
    }
}
