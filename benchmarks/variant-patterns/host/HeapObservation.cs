using System.Runtime.InteropServices;

// Observe the already optimized image by replacing only its own three heap IAT
// entries. Timing and process-memory modes never install these callbacks.
static class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int rounds, int seed);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint Allocate(nint heap, uint flags, nuint bytes);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int Release(nint heap, uint flags, nint pointer);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint Resize(nint heap, uint flags, nint pointer, nuint bytes);
    public sealed record Event(string Kind, int Id, long RequestedBytes);
    public sealed record Observation(string Export, int Rounds, int Seed, int Actual, int Allocations, int Frees,
        int Reallocations, long TotalRequestedBytes, long PeakLiveRequestedBytes, long PeakLiveHeapSizeBytes,
        int PeakLiveBlocks, int RemainingBlocks, long RemainingRequestedBytes,
        Dictionary<string, int> AllocationHistogram, List<Event> Events);

    public static object Run(string path)
    {
        var handle = NativeLibrary.Load(path);
        try
        {
            var kernels = new Dictionary<string, Kernel>();
            foreach (string name in new[] { "scalar", "fields", "guarded", "retained" })
            {
                var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(handle, name));
                if (kernel(1, 7) != VariantPatternCostMeasure.Expected(name, 1, 7)) throw new Exception("heap warmup");
                kernels.Add(name, kernel);
            }
            using var observer = new Observer(handle);
            var rows = new List<Observation>();
            foreach (var (name, kernel) in kernels)
            foreach (int rounds in new[] { -1, 0, 1, 7, 8, 15, 16, 31, 32, 33, 257, 4096, 65536 })
            foreach (int seed in new[] { int.MinValue, -17, 0, 7, int.MaxValue, 65535, 65536 })
            {
                observer.Reset(rounds <= 8);
                int actual = kernel(rounds, seed);
                if (actual != VariantPatternCostMeasure.Expected(name, rounds, seed)) throw new Exception("heap output");
                rows.Add(observer.Finish(name, rounds, seed, actual));
            }
            return new { PatchedImports = observer.PatchedImports, Rows = rows,
                Scope = "Module-local IAT callbacks after optimization; requested live bytes and HeapSize block extent, excluding allocator metadata and internal resize transients. Separate processes from timing and working-set measurements." };
        }
        finally { NativeLibrary.Free(handle); }
    }

    private sealed class Observer : IDisposable
    {
        private readonly List<(nint Slot, nint Original)> patches = [];
        private readonly Dictionary<nint, (int Id, long Requested, long Extent)> live = [];
        private readonly List<string> errors = [];
        private readonly Allocate allocate;
        private readonly Release release;
        private readonly Resize resize;
        private readonly Allocate originalAllocate;
        private readonly Release originalRelease;
        private readonly Resize originalResize;
        private int allocations, frees, reallocations, peakBlocks;
        private long totalRequested, currentRequested, peakRequested, currentExtent, peakExtent;
        private bool trace;
        private Dictionary<string, int> histogram = [];
        private List<Event> events = [];
        public List<string> PatchedImports { get; } = [];

        public Observer(nint module)
        {
            var imports = Imports(module);
            originalAllocate = Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
            originalRelease = Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
            originalResize = Marshal.GetDelegateForFunctionPointer<Resize>(Marshal.ReadIntPtr(imports["HeapReAlloc"]));
            allocate = OnAllocate; release = OnRelease; resize = OnResize;
            try
            {
                Install("HeapAlloc", allocate);
                Install("HeapFree", release);
                Install("HeapReAlloc", resize);
            }
            catch { Dispose(); throw; }

            void Install(string name, Delegate callback)
            {
                nint slot = imports[name], original = Marshal.ReadIntPtr(slot);
                WritePointer(slot, Marshal.GetFunctionPointerForDelegate(callback));
                patches.Add((slot, original));
                PatchedImports.Add(name);
            }
        }

        public void Reset(bool recordEvents)
        {
            if (live.Count != 0 || errors.Count != 0) throw new Exception("Previous observation did not balance.");
            allocations = frees = reallocations = peakBlocks = 0;
            totalRequested = currentRequested = peakRequested = currentExtent = peakExtent = 0;
            trace = recordEvents; histogram = []; events = [];
        }

        public Observation Finish(string name, int rounds, int seed, int actual)
        {
            if (errors.Count != 0) throw new Exception(string.Join("; ", errors));
            if (live.Count != 0 || currentRequested != 0 || currentExtent != 0) throw new Exception("Native heap leak.");
            return new(name, rounds, seed, actual, allocations, frees, reallocations, totalRequested,
                peakRequested, peakExtent, peakBlocks, live.Count, currentRequested, histogram, events);
        }

        private nint OnAllocate(nint heap, uint flags, nuint bytes)
        {
            nint pointer = originalAllocate(heap, flags, bytes);
            try
            {
                long requested = checked((long)bytes), extent = Extent(heap, pointer, requested);
                int id = ++allocations;
                if (!live.TryAdd(pointer, (id, requested, extent))) errors.Add("Duplicate allocation.");
                totalRequested += requested; currentRequested += requested; currentExtent += extent;
                peakRequested = Math.Max(peakRequested, currentRequested);
                peakExtent = Math.Max(peakExtent, currentExtent); peakBlocks = Math.Max(peakBlocks, live.Count);
                string key = requested+"/"+flags;
                histogram[key] = histogram.GetValueOrDefault(key)+1;
                if (trace) events.Add(new("allocate", id, requested));
            }
            catch (Exception error) { errors.Add(error.Message); }
            return pointer;
        }

        private int OnRelease(nint heap, uint flags, nint pointer)
        {
            int result = originalRelease(heap, flags, pointer);
            try
            {
                if (result == 0 || !live.Remove(pointer, out var block)) errors.Add("Invalid native release.");
                else
                {
                    frees++; currentRequested -= block.Requested; currentExtent -= block.Extent;
                    if (trace) events.Add(new("free", block.Id, block.Requested));
                }
            }
            catch (Exception error) { errors.Add(error.Message); }
            return result;
        }

        private nint OnResize(nint heap, uint flags, nint pointer, nuint bytes)
        {
            nint replacement = originalResize(heap, flags, pointer, bytes);
            try
            {
                reallocations++;
                if (replacement == 0 || !live.Remove(pointer, out var block)) errors.Add("Invalid native resize.");
                else
                {
                    long requested = checked((long)bytes), extent = Extent(heap, replacement, requested);
                    live.Add(replacement, (block.Id, requested, extent));
                    currentRequested += requested-block.Requested; currentExtent += extent-block.Extent;
                    peakRequested = Math.Max(peakRequested, currentRequested); peakExtent = Math.Max(peakExtent, currentExtent);
                    if (trace) events.Add(new("resize", block.Id, requested));
                }
            }
            catch (Exception error) { errors.Add(error.Message); }
            return replacement;
        }

        private static long Extent(nint heap, nint pointer, long requested)
        {
            nuint extent = HeapSize(heap, 0, pointer);
            if (pointer == 0 || extent == nuint.MaxValue || extent < (nuint)requested) throw new Exception("Invalid HeapSize.");
            return checked((long)extent);
        }

        public void Dispose()
        {
            foreach (var patch in patches.AsEnumerable().Reverse()) WritePointer(patch.Slot, patch.Original);
            patches.Clear();
            GC.KeepAlive(allocate); GC.KeepAlive(release); GC.KeepAlive(resize);
        }
    }

    private static Dictionary<string, nint> Imports(nint module)
    {
        int header = Marshal.ReadInt32(module+0x3C)+24;
        if (Marshal.ReadInt16(module+header) != 0x20B) throw new Exception("Expected PE32+.");
        int directory = Marshal.ReadInt32(module+header+120);
        var result = new Dictionary<string, nint>();
        for (int at = directory; Marshal.ReadInt32(module+at+12) != 0; at += 20)
        {
            int lookup = Marshal.ReadInt32(module+at), table = Marshal.ReadInt32(module+at+16);
            if (lookup == 0) throw new Exception("Import names required for observation.");
            for (int i = 0; ; i++)
            {
                long name = Marshal.ReadInt64(module+lookup+8*i);
                if (name == 0) break;
                if (name < 0) continue;
                string symbol = Marshal.PtrToStringAnsi(module+checked((int)name)+2)!;
                if (symbol is "HeapAlloc" or "HeapFree" or "HeapReAlloc") result.Add(symbol, module+table+8*i);
            }
        }
        return result;
    }

    private static void WritePointer(nint slot, nint pointer)
    {
        if (!VirtualProtect(slot, 8, 4, out uint protection)) throw new Exception("IAT protection change failed.");
        Marshal.WriteIntPtr(slot, pointer);
        if (!VirtualProtect(slot, 8, protection, out _)) throw new Exception("IAT protection restoration failed.");
    }

    [DllImport("kernel32.dll")]
    private static extern nuint HeapSize(nint heap, uint flags, nint pointer);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint previous);
}
