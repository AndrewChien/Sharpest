using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class VariantReturnRecursiveProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds,int seed);
    public sealed record Output(string Implementation,int Rounds,int Seed,int Expected,int Actual);

    public static List<Output> Run(string directory)
    {
        var records=new List<Output>();
        foreach(var implementation in new[] { "sharpest","rust","before" })
        {
            var handle=NativeLibrary.Load(System.IO.Path.Combine(directory,implementation+".dll"));
            try
            {
                var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,"recursive"));
                foreach(int rounds in new[] { -1,0,1,7,8,15,16,31,32,33,257,4096 })
                foreach(int seed in new[] { int.MinValue,-17,0,7,int.MaxValue })
                {
                    int expected=Expected(rounds,seed),actual=kernel(rounds,seed);
                    if(actual!=expected) throw new Exception($"{implementation}/{rounds}/{seed}: {actual} != {expected}");
                    records.Add(new(implementation,rounds,seed,expected,actual));
                }
            }
            finally { NativeLibrary.Free(handle); }
        }
        return records;
    }

    private static int Expected(int rounds,int seed)
    {
        if(rounds<0) return -1;
        long total=0;
        for(long i=0;i<rounds;i++)
        {
            long input=(seed+17*i)&65535,depth=5+(input&3),last=input+depth;
            total+=(last&15)==0 ? 31 : ((3*last+1+depth*input+depth*(depth-1)/2)&65535)+3*((5*last+7)&65535);
        }
        return (int)(total&65535);
    }
}
