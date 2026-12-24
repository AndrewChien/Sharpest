using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class VariantProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);

    public sealed class Output
    {
        public string Implementation { get; set; } = "";
        public string Export { get; set; } = "";
        public int Rounds { get; set; }
        public int Seed { get; set; }
        public int Expected { get; set; }
        public int Actual { get; set; }
    }

    private static int Expected(string export, int rounds, int seed)
    {
        if (rounds<0) return -1;
        long total=0;
        for (long i=0; i<rounds; i++)
        {
            if (export=="owned")
            {
                long start=seed+i, count=3+(start&7), failAt=(start>>4)&15;
                if (failAt<count) total+=31;
                else for (long j=0; j<count; j++) total+=(j+1)*((start+17*j)&65535);
            }
            else
            {
                long input=(seed+17*i)&65535;
                if ((input & (export is "scalar" or "niche" or "boolean" ? 7 : 15))==0) total+=31;
                else
                {
                    if (export=="boolean") total+=(input&1)!=0 ? 17 : 7;
                    else
                    {
                        total+=(input*3+1)&65535;
                        if (export is "fields" or "both" or "embedded") total+=3*((input*5+7)&65535);
                    }
                }
            }
        }
        return (int)(total&65535);
    }

    public static List<Output> Run(string sharpestPath, string rustPath)
    {
        var result = new List<Output>();
        var paths = new[] { sharpestPath, rustPath };
        var names = new[] { "Sharpest", "Rust" };
        for (int implementation=0; implementation<paths.Length; implementation++)
        {
            var handle = NativeLibrary.Load(paths[implementation]);
            try
            {
                foreach (string export in new[] { "scalar", "fields", "owned", "niche", "both", "boolean", "embedded" })
                {
                    var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,export));
                    foreach (int rounds in new[] { -1,0,1,2,31,257,4096 })
                    foreach (int seed in new[] { int.MinValue,-17,0,7,int.MaxValue })
                    {
                        int expected=Expected(export,rounds,seed), actual=kernel(rounds,seed);
                        if (actual!=expected) throw new InvalidOperationException($"{names[implementation]}/{export}({rounds},{seed}): {actual} != {expected}");
                        result.Add(new Output { Implementation=names[implementation], Export=export,
                            Rounds=rounds, Seed=seed, Expected=expected, Actual=actual });
                    }
                }
            }
            finally { NativeLibrary.Free(handle); }
        }
        return result;
    }
}
