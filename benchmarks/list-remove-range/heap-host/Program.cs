using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if(args.Length!=1)throw new ArgumentException("<native.dll>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.RemoveRange(Path.GetFullPath(args[0]))));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int RangeKernel(int width,int index,int count,int seed);
    [DllImport("kernel32",EntryPoint="GetProcessHeap")] private static extern nint ProcessHeap();
    [DllImport("kernel32",CharSet=CharSet.Unicode)] private static extern uint GetModuleFileNameW(nint module,StringBuilder path,uint size);

    public static object RemoveRange(string path)
    {
        string identity=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module=NativeLibrary.Load(path);
        try
        {
            var actualPath=new StringBuilder(32768);
            if(GetModuleFileNameW(module,actualPath,32768)==0||!string.Equals(Path.GetFullPath(actualPath.ToString()),path,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Actual loaded module differs.");
            string[] names=["scalar","scalar_repeated","owned","owned_repeated"];
            var addresses=names.Select(n=>NativeLibrary.GetExport(module,n)).ToArray();
            var kernels=addresses.Select(p=>Marshal.GetDelegateForFunctionPointer<RangeKernel>(p)).ToArray();
            foreach(var kernel in kernels)_=kernel(0,0,0,0);
            var controls=new List<object>();
            foreach(bool resize in new[]{false,true})
            {
                using var observer=new Observer(module);
                var imports=Imports(module);
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=ProcessHeap(),block=allocate(heap,0,17);
                if(block==0)throw new InvalidOperationException("IAT allocation control failed.");
                if(resize)
                {
                    var reallocate=Marshal.GetDelegateForFunctionPointer<Resize>(Marshal.ReadIntPtr(imports["HeapReAlloc"]));
                    block=reallocate(heap,0,block,33);
                    if(block==0)throw new InvalidOperationException("IAT resize control failed.");
                }
                if(release(heap,0,block)==0)throw new InvalidOperationException("IAT release control failed.");
                controls.Add(observer.BufferResult(resize?"iat-resize-control":"iat-control",17,0,0));
            }
            (int Index,int Count)[] ranges=[(int.MinValue,int.MaxValue),(-1,1),(0,int.MinValue),(1,-1),(0,0),(0,8),(0,int.MaxValue),
                (1,1),(4,8),(8,8),(64,128),(int.MaxValue,0),(int.MaxValue,int.MaxValue)];
            var rows=new List<object>();
            foreach(int width in new[]{int.MinValue,-1,0,1,12,16,256,int.MaxValue})
            foreach(var range in ranges)
            foreach(int seed in new[]{7,int.MinValue})
            for(int index=0;index<names.Length;index++)
            {
                int unobserved=kernels[index](width,range.Index,range.Count,seed);
                using var observer=new Observer(module);
                int output=kernels[index](width,range.Index,range.Count,seed);
                if(output!=unobserved)throw new InvalidOperationException("Instrumented result differs.");
                rows.Add(new{Width=width,range.Index,range.Count,Seed=seed,Name=names[index],UnobservedOutput=unobserved,
                    Heap=observer.BufferResult(names[index],width,seed,output)});
            }
            if(identity!=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())throw new InvalidOperationException("Library changed.");
            return new{PrimaryBaseline="Rust",Runtime=Environment.Version.ToString(),LibrarySha256=identity,Path=actualPath.ToString(),
                Base=(long)module,Exports=names.Select((name,i)=>new{Name=name,Address=(long)addresses[i]}),Controls=controls,Rows=rows};
        }
        finally{NativeLibrary.Free(module);}
    }
}
