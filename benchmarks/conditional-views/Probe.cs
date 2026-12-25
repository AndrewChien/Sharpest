using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class ConditionalViewProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Kernel(int count,int seed);
    public sealed record Output(string Profile,string Implementation,string Export,int Count,int Seed,int Actual);

    public static List<Output> Run(string path,string implementation,string profile)
    {
        var rows=new List<Output>();
        var module=NativeLibrary.Load(path);
        try
        {
            foreach(string name in new[] { "read","mutate","nested" })
            {
                var run=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module,name));
                foreach(int count in new[] { -1,0,1,2,31,257,4096,65536 })
                foreach(int seed in new[] { int.MinValue,-17,0,2,7,int.MaxValue })
                    rows.Add(new(profile,implementation,name,count,seed,run(count,seed)));
            }
        }
        finally { NativeLibrary.Free(module); }
        return rows;
    }
}
