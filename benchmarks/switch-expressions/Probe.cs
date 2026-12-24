using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class SwitchExpressionProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds,int seed);
    public sealed record Output(string Implementation,string Export,int Rounds,int Seed,int Expected,int Actual);
    public static List<Output> Run(string directory)
    {
        var records=new List<Output>();
        foreach(var implementation in new[] { "sharpest","rust" })
        {
            var handle=NativeLibrary.Load(System.IO.Path.Combine(directory,implementation+".dll"));
            try
            {
                foreach(string export in new[] { "dense","ranges","guarded","owned" })
                {
                    var kernel=Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle,export));
                    foreach(int rounds in new[] { -1,0,1,7,8,15,16,31,32,33,257,4096,65536 })
                    foreach(int seed in new[] { int.MinValue,-17,0,7,int.MaxValue,63,64,127,128,511,512,1023,1024,4095,4096 })
                    {
                        int expected=Expected(export,rounds,seed),actual=kernel(rounds,seed);
                        if(actual!=expected) throw new Exception($"{implementation}/{export}/{rounds}/{seed}: {actual} != {expected}");
                        records.Add(new(implementation,export,rounds,seed,expected,actual));
                    }
                }
            }
            finally { NativeLibrary.Free(handle); }
        }
        return records;
    }

    private static int Expected(string export,int rounds,int seed)
    {
        if(rounds<0) return -1;
        long total=0;
        int marker=0;
        int[] table={11,23,7,19,41,3,31,13};
        for(long i=0;i<rounds;i++)
        {
            int value=(int)((seed+17*i)&65535),result;
            if(export=="dense") result=table[value%8];
            else if(export=="ranges")
            {
                if(value<64) result=3*value;
                else if(value>=128 && value<512) result=value^85;
                else if(value>=1024 && value<=4095) result=value+7;
                else if(value%2==0) result=value/2;
                else result=5*value;
            }
            else if(export=="owned") result=value%8==0 ? 31 : (3*value+1)%65536;
            else
            {
                if(value<4) { marker++; result=marker; }
                else { marker+=2; result=value+marker; }
                marker%=256;
            }
            total+=result;
        }
        return (int)(total%65536);
    }
}
