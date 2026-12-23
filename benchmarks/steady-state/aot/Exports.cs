using System.Runtime.InteropServices;
using Sharpest.Benchmarks;

public static class Exports
{
    [UnmanagedCallersOnly(EntryPoint = "integer")]
    public static int Integer(int rounds, int seed) => Kernels.Integer(rounds, seed);

    [UnmanagedCallersOnly(EntryPoint = "structs")]
    public static int Struct(int rounds, int seed) => Kernels.Struct(rounds, seed);
}
