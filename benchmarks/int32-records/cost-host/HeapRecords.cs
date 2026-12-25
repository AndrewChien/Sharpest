using System.Runtime.InteropServices;

static partial class HeapObservation
{
    public sealed record RecordResult(string Method,int ImportedAllocatorSlots,int[] Values,object? Calibration,object? Heap);

    public static RecordResult Records(string path,nint pointer,int length)
    {
        nint module=NativeLibrary.Load(path);
        try
        {
            var kernel=Marshal.GetDelegateForFunctionPointer<RecordBench.Kernel>(NativeLibrary.GetExport(module,"summarize"));
            var imports=Imports(module);
            var values=new int[4];
            if(imports.Count==0)
            {
                for(int part=0;part<4;part++) values[part]=kernel(pointer,length,part);
                return new("NoAllocatorImports",0,values,null,null);
            }
            object calibration;
            using(var observer=new Observer(module))
            {
                // Invoke through the actual patched IAT slots, then restore and start
                // a fresh observer so the positive control is outside parser counts.
                var allocate=Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release=Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap=GetProcessHeap(),block=allocate(heap,0,17);
                if(block==0) throw new InvalidOperationException("Heap hook control allocation failed.");
                if(imports.TryGetValue("HeapReAlloc",out nint slot))
                {
                    var resize=Marshal.GetDelegateForFunctionPointer<Resize>(Marshal.ReadIntPtr(slot));
                    block=resize(heap,0,block,33);
                    if(block==0) throw new InvalidOperationException("Heap hook control reallocation failed.");
                }
                if(release(heap,0,block)==0) throw new InvalidOperationException("Heap hook control release failed.");
                calibration=observer.BufferResult("iat-control",17,0,0);
            }
            using(var observer=new Observer(module))
            {
                for(int part=0;part<4;part++) values[part]=kernel(pointer,length,part);
                return new("PatchedModuleIAT",imports.Count,values,calibration,
                    observer.BufferResult("summarize",length,0,values[1]));
            }
        }
        finally {NativeLibrary.Free(module);}
    }

    [DllImport("kernel32.dll")] private static extern nint GetProcessHeap();
}
