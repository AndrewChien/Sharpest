using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=3)throw new ArgumentException("<native.dll> <inputs.bin> <new-outputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Outputs(Path.GetFullPath(args[0]),args[1],args[2])));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Scalar(int a,int b,int flag);
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();

    public static object Outputs(string path,string inputs,string outputs)
    {
        var identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            string[] names=["inferred","typed","discard","owned","owned_discard"];
            if(NativeLibrary.TryGetExport(module,"inferred_control",out _))
                names=[..names,..names.Select(n=>n+"_control")];
            var kernels=names.Select(n=>Marshal.GetDelegateForFunctionPointer<Scalar>(NativeLibrary.GetExport(module,n))).ToArray();
            foreach(var kernel in kernels)_=kernel(0,0,0);
            object calibration;
            using(var observer=new Observer(module))
            {
                var imports=Imports(module);
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0||release(heap,0,block)==0)throw new InvalidOperationException("IAT control failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using var reader=new BinaryReader(File.OpenRead(inputs));
            using var writer=new BinaryWriter(new FileStream(outputs,FileMode.CreateNew));
            int count=reader.ReadInt32();var observations=new List<object>();
            for(int index=0;index<count;index++)
            {
                int a=reader.ReadInt32(),b=reader.ReadInt32(),flag=reader.ReadInt32();
                for(int k=0;k<kernels.Length;k++)
                {
                    int actual=kernels[k](a,b,flag);writer.Write(actual);
                    if(index<16||index%4096==0)
                    {
                        using var observer=new Observer(module);int observed=kernels[k](a,b,flag);
                        if(actual!=observed)throw new InvalidOperationException("Observed output differs.");
                        observations.Add(new{Index=index,Kernel=names[k],Heap=observer.BufferResult(names[k],a,flag,observed)});
                    }
                }
            }
            if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidOperationException("Trailing input.");
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,Names=names,Count=count,Calibration=calibration,Observations=observations};
        }
        finally { NativeLibrary.Free(module); }
    }
}
