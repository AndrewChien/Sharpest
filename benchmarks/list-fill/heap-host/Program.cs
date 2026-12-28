using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if(args.Length!=1)throw new ArgumentException("<native.dll>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Fill(Path.GetFullPath(args[0]))));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int FillKernel(int width,int rounds,int seed);
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();
    [DllImport("kernel32",CharSet=CharSet.Unicode)] private static extern uint GetModuleFileNameW(nint module,StringBuilder path,uint size);

    public static object Fill(string path)
    {
        string identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            var actualPath=new StringBuilder(32768);
            if(GetModuleFileNameW(module,actualPath,32768)==0||!string.Equals(Path.GetFullPath(actualPath.ToString()),path,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Actual loaded module differs.");
            string[] names=["scalar","scalar_control","owned","owned_control"];
            var addresses=names.Select(n=>NativeLibrary.GetExport(module,n)).ToArray();
            var kernels=addresses.Select(p=>Marshal.GetDelegateForFunctionPointer<FillKernel>(p)).ToArray();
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
            var rows=new List<object>();
            foreach(int width in new[]{0,1,12,256})
            foreach(int rounds in new[]{0,1,4})
            foreach(int seed in new[]{7,int.MinValue})
            for(int index=0;index<names.Length;index++)
            {
                int expected=kernels[index](width,rounds,seed);
                using var observer=new Observer(module);
                int output=kernels[index](width,rounds,seed);
                if(output!=expected)throw new InvalidOperationException("Instrumented result differs.");
                rows.Add(new{Width=width,Rounds=rounds,Seed=seed,Name=names[index],Heap=observer.BufferResult(names[index],width,seed,output)});
            }
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,Path=actualPath.ToString(),
                Base=(long)module,Exports=names.Select((name,i)=>new{Name=name,Address=(long)addresses[i]}),Calibration=calibration,Rows=rows};
        }
        finally{NativeLibrary.Free(module);}
    }
}
