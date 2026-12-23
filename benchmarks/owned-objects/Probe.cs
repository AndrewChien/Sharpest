using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static class OwnedObjectProbe
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);

    public sealed class Sample
    {
        public string Implementation { get; set; } = "";
        public int Block { get; set; }
        public int Order { get; set; }
        public int Rounds { get; set; }
        public int Seed { get; set; }
        public int Output { get; set; }
        public double ElapsedMs { get; set; }
    }

    public sealed class Report
    {
        public int ValidatedOutputs { get; set; }
        public List<Sample> Samples { get; set; } = new List<Sample>();
    }

    public static Report Run(string sharpestPath, string rustPath) => RunKernel(sharpestPath,rustPath,"owned",Oracle);
    public static Report RunBorrowed(string sharpestPath, string rustPath) => RunKernel(sharpestPath,rustPath,"borrowed",BorrowedOracle);
    public static Report RunNested(string sharpestPath, string rustPath) => RunKernel(sharpestPath,rustPath,"nested",NestedOracle);
    public static Report RunInlineOwned(string sharpestPath, string rustPath) => RunKernel(sharpestPath,rustPath,"inline_owned",NestedOracle);
    public static Report RunPartialOwned(string sharpestPath, string rustPath) => RunKernel(sharpestPath,rustPath,"partial_owned",PartialOracle);
    public static Report RunTransferOwned(string sharpestPath, string rustPath) => RunKernel(sharpestPath,rustPath,"transfer_owned",TransferOracle);

    private static Report RunKernel(string sharpestPath,string rustPath,string export,Func<int,int,int> oracle)
    {
        var sharpestHandle = NativeLibrary.Load(sharpestPath);
        var rustHandle = NativeLibrary.Load(rustPath);
        try
        {
            var kernels = new[]
            {
                Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(sharpestHandle, export)),
                Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(rustHandle, export))
            };
            var names = new[] { "Sharpest", "Rust" };
            var report = new Report();
            foreach (int rounds in new[] { -1, 0, 1, 2, 31, 257, 4096 })
            foreach (int seed in new[] { int.MinValue, -17, 0, 7, int.MaxValue })
            foreach (var kernel in kernels)
            {
                Validate(kernel(rounds, seed), oracle(rounds, seed));
                report.ValidatedOutputs++;
            }
            const int measuredRounds = 100_000;
            foreach (var kernel in kernels)
                for (int i = 0; i < 8; i++) kernel(measuredRounds, i);
            var random = new Random(32749);
            for (int block = 0; block < 15; block++)
            {
                int seed = random.Next();
                int first = random.Next(2);
                for (int order = 0; order < 2; order++)
                {
                    int index = (first + order) % 2;
                    long start = Stopwatch.GetTimestamp();
                    int output = kernels[index](measuredRounds, seed);
                    long elapsed = Stopwatch.GetTimestamp() - start;
                    Validate(output, oracle(measuredRounds, seed));
                    report.ValidatedOutputs++;
                    report.Samples.Add(new Sample
                    {
                        Implementation = names[index], Block = block, Order = order,
                        Rounds = measuredRounds, Seed = seed, Output = output,
                        ElapsedMs = elapsed * 1000.0 / Stopwatch.Frequency
                    });
                }
            }
            return report;
        }
        finally
        {
            NativeLibrary.Free(rustHandle);
            NativeLibrary.Free(sharpestHandle);
        }
    }

    private static int Oracle(int rounds, int seed)
    {
        long checksum = seed & 65535;
        for (long step = 0; step < rounds; step++)
        {
            long value = ((checksum + step) % 65536 * 17 + 5 + step) % 65536;
            checksum = ((checksum ^ value) + (step % 2 == 0 ? 5 : 4)) % 65536;
        }
        return (int)checksum;
    }

    private static int BorrowedOracle(int rounds,int seed)
    {
        // Closed form of the modular tree recurrence; no object, mutation or recursive evaluation.
        long factor=1, offset=0, pointFactor=0;
        for(int depth=0;depth<5;depth++)
        {
            offset=(18*offset+20*factor)%65536;
            pointFactor=(18*pointFactor+1)%65536;
            factor=18*factor%65536;
        }
        long checksum=seed&65535;
        for(long step=0;step<rounds;step++)
        {
            long value=((checksum+step)%65536*17+5+step)%65536;
            long point=step%2==0 ? 5 : 4;
            long visited=(factor*(value+step)+offset+pointFactor*point)%65536;
            checksum=((checksum+visited)^point)&65535;
        }
        return (int)checksum;
    }

    private static void Validate(int actual, int expected)
    {
        if (actual != expected) throw new InvalidOperationException($"{actual}, expected {expected}");
    }

    private static int NestedOracle(int rounds,int seed)
        => TreeOracle(rounds,seed,replaceLeft:true);

    private static int PartialOracle(int rounds,int seed)
        => TreeOracle(rounds,seed,replaceLeft:false);

    private static int TransferOracle(int rounds,int seed)
        => TreeOracle(rounds,seed,replaceLeft:false,transferRight:true);

    private static int TreeOracle(int rounds,int seed,bool replaceLeft,bool transferRight=false)
    {
        // Coefficients of the recursion, evaluated without objects, borrows or recursive calls.
        long factor=1, offset=0, tagFactor=0;
        for(int depth=0;depth<5;depth++)
        {
            offset=(18*offset+20*factor)%65536;
            tagFactor=(18*tagFactor+1)%65536;
            factor=18*factor%65536;
        }
        long checksum=seed&65535;
        for(long step=0;step<rounds;step++)
        {
            long right=(checksum*3+step)%65536;
            long left=(checksum+step)%65536;
            if(replaceLeft) left=(left*17+right+5)%65536;
            long tag=step%8;
            long visited=(factor*(left+3*right+step+tag)+offset+tagFactor*tag)%65536;
            if(transferRight) visited+=(factor*(4*right+step+tag)+offset+tagFactor*tag)%65536;
            checksum=(checksum+visited)%65536;
        }
        return (int)checksum;
    }
}
