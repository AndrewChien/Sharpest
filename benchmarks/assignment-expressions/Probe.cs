using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class AssignmentExpressionProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int seed);

    public sealed class Output
    {
        public string Implementation { get; set; } = "";
        public int Seed { get; set; }
        public int Expected { get; set; }
        public int Actual { get; set; }
    }

    public static List<Output> Run(string sharpestPath,string expandedPath,string rustPath)
    {
        var seeds = new List<int> { int.MinValue,-17,-1,0,1,7,int.MaxValue };
        var random = new Random(617);
        for (int i=0;i<32;i++) seeds.Add((int)random.NextInt64(int.MinValue,(long)int.MaxValue+1));
        var result = new List<Output>();
        var paths = new[] { sharpestPath,expandedPath,rustPath };
        var names = new[] { "Sharpest","SharpestExpanded","Rust" };
        for (int implementation=0;implementation<paths.Length;implementation++)
        {
            var handle = NativeLibrary.Load(paths[implementation]);
            try
            {
                var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,"heap_embedded"));
                foreach (int seed in seeds)
                {
                    int expected=unchecked(seed*2+8);
                    int actual=kernel(seed);
                    if (actual!=expected) throw new InvalidOperationException($"{names[implementation]}({seed}): {actual} != {expected}");
                    result.Add(new Output { Implementation=names[implementation],Seed=seed,Expected=expected,Actual=actual });
                }
            }
            finally { NativeLibrary.Free(handle); }
        }
        return result;
    }
}
