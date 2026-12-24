using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

if (args.Length == 5 && args[0] == "heap")
{
    string path = Path.GetFullPath(args[1]);
    int depth = int.Parse(args[2]), rounds = int.Parse(args[3]), seed = int.Parse(args[4]);
    Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Run(path, depth, rounds, seed)));
    return;
}

if (args.Length == 5 && args[0] == "heapbuffer")
{
    string path = Path.GetFullPath(args[1]);
    string export = args[2];
    int count = int.Parse(args[3]), seed = int.Parse(args[4]);
    Console.WriteLine(JsonSerializer.Serialize(HeapObservation.RunBuffer(path, export, count, seed)));
    return;
}

if (args.Length != 5) throw new ArgumentException("<library|empty> <dll-dir> <depth> <rounds> <seed>, heap <dll-path> <depth> <rounds> <seed>, or heapbuffer <dll-path> <export> <count> <seed>");
int runDepth = int.Parse(args[2]), runRounds = int.Parse(args[3]), runSeed = int.Parse(args[4]);
long baseline = Process.GetCurrentProcess().WorkingSet64;
int output = runSeed & 65535;
if (args[0] != "empty")
{
    var h = NativeLibrary.Load(Path.GetFullPath(Path.Combine(args[1], args[0] + ".dll")));
    var fn = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(h, "retained"));
    for (int i = 0; i < 4; i++) output = fn(runDepth, runRounds, runSeed);
}
using var p = Process.GetCurrentProcess(); p.Refresh();
Console.WriteLine(JsonSerializer.Serialize(new { Kind = args[0], Depth = runDepth, Rounds = runRounds, Seed = runSeed, Output = output, BaselineWorkingSet = baseline, WorkingSet = p.WorkingSet64, PeakWorkingSet = p.PeakWorkingSet64, PrivateBytes = p.PrivateMemorySize64 }));
[UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Kernel(int depth, int rounds, int seed);
