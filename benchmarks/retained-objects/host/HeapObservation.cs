using System.Runtime.InteropServices;

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Kernel(int depth, int rounds, int seed);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint Allocate(nint heap, uint flags, nuint bytes);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int Release(nint heap, uint flags, nint pointer);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate nint Resize(nint heap, uint flags, nint pointer, nuint bytes);
    private sealed record Block(int Id, long Requested, long Extent);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int BufferKernel(int count, int seed);

    public static object RunBuffer(string path, string export, int count, int seed)
    {
        nint module = NativeLibrary.Load(path);
        try
        {
            var kernel = Marshal.GetDelegateForFunctionPointer<BufferKernel>(NativeLibrary.GetExport(module, export));
            _ = kernel(0, seed);
            using var observer = new Observer(module);
            int output = kernel(count, seed);
            return observer.BufferResult(export, count, seed, output);
        }
        finally { NativeLibrary.Free(module); }
    }

    public static object Run(string path, int depth, int rounds, int seed)
    {
        nint module = NativeLibrary.Load(path);
        try
        {
            var kernel = Marshal.GetDelegateForFunctionPointer<Kernel>(NativeLibrary.GetExport(module, "retained"));
            _ = kernel(1, 1, seed);
            using var observer = new Observer(module);
            int output = kernel(depth, rounds, seed);
            return observer.Result(depth, rounds, seed, output);
        }
        finally { NativeLibrary.Free(module); }
    }

    private sealed class Observer : IDisposable
    {
        private readonly List<(nint Slot, nint Original)> patches = [];
        private readonly Dictionary<nint, Block> live = [];
        private readonly List<string> errors = [];
        private readonly Allocate allocate, originalAllocate;
        private readonly Release release, originalRelease;
        private readonly Resize? resize, originalResize;
        private int allocations, frees, reallocations, peakBlocks;
        private long totalRequested, totalResizeRequested, currentRequested, peakRequested, currentExtent, peakExtent;
        private readonly Dictionary<string, int> histogram = [];

        public Observer(nint module)
        {
            var imports = Imports(module);
            if (!imports.TryGetValue("HeapAlloc", out nint allocSlot) || !imports.TryGetValue("HeapFree", out nint freeSlot))
                throw new InvalidOperationException("Native module must import HeapAlloc and HeapFree.");
            originalAllocate = Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(allocSlot));
            originalRelease = Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(freeSlot));
            nint resizeSlot = imports.GetValueOrDefault("HeapReAlloc");
            originalResize = resizeSlot == 0 ? null : Marshal.GetDelegateForFunctionPointer<Resize>(Marshal.ReadIntPtr(resizeSlot));
            allocate = OnAllocate; release = OnRelease; resize = originalResize is null ? null : OnResize;
            try
            {
                Install(allocSlot, allocate);
                Install(freeSlot, release);
                if (resizeSlot != 0 && resize is not null) Install(resizeSlot, resize);
            }
            catch { Dispose(); throw; }
        }

        private void Install(nint slot, Delegate callback)
        {
            nint original = Marshal.ReadIntPtr(slot);
            WritePointer(slot, Marshal.GetFunctionPointerForDelegate(callback));
            patches.Add((slot, original));
        }

        public object Result(int depth, int rounds, int seed, int output)
        {
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors));
            if (live.Count != 0 || currentRequested != 0 || currentExtent != 0)
                throw new InvalidOperationException("Observed heap did not balance.");
            return new
            {
                PrimaryBaseline = "Rust", Depth = depth, Rounds = rounds, Seed = seed, Output = output,
                Allocations = allocations, Frees = frees, Reallocations = reallocations,
                TotalRequestedBytes = totalRequested, TotalResizeRequestedBytes = totalResizeRequested, PeakLiveRequestedBytes = peakRequested,
                PeakLiveHeapBytes = peakExtent, PeakLiveBlocks = peakBlocks,
                RemainingBlocks = live.Count, RemainingRequestedBytes = currentRequested,
                AllocationHistogram = histogram
            };
        }

        public object BufferResult(string export, int count, int seed, int output)
        {
            if (errors.Count != 0) throw new InvalidOperationException(string.Join("; ", errors));
            if (live.Count != 0 || currentRequested != 0 || currentExtent != 0)
                throw new InvalidOperationException("Observed heap did not balance.");
            return new
            {
                PrimaryBaseline = "Rust", Export = export, Count = count, Seed = seed, Output = output,
                Allocations = allocations, Frees = frees, Reallocations = reallocations,
                TotalRequestedBytes = totalRequested, TotalResizeRequestedBytes = totalResizeRequested, PeakLiveRequestedBytes = peakRequested,
                PeakLiveHeapBytes = peakExtent, PeakLiveBlocks = peakBlocks,
                RemainingBlocks = live.Count, RemainingRequestedBytes = currentRequested,
                AllocationHistogram = histogram
            };
        }
        private nint OnAllocate(nint heap, uint flags, nuint bytes)
        {
            nint pointer = originalAllocate(heap, flags, bytes);
            if (pointer == 0) { errors.Add("HeapAlloc failed."); return pointer; }
            try
            {
                long requested = checked((long)bytes), extent = HeapExtent(heap, pointer, requested);
                if (!live.TryAdd(pointer, new(++allocations, requested, extent))) errors.Add("Duplicate allocation address.");
                totalRequested += requested; currentRequested += requested; currentExtent += extent;
                peakRequested = Math.Max(peakRequested, currentRequested);
                peakExtent = Math.Max(peakExtent, currentExtent); peakBlocks = Math.Max(peakBlocks, live.Count);
                string key = requested + "/" + flags;
                histogram[key] = histogram.GetValueOrDefault(key) + 1;
            }
            catch (Exception error) { errors.Add(error.Message); }
            return pointer;
        }

        private int OnRelease(nint heap, uint flags, nint pointer)
        {
            int result = originalRelease(heap, flags, pointer);
            if (result == 0 || !live.Remove(pointer, out Block? block)) errors.Add("Invalid HeapFree.");
            else { frees++; currentRequested -= block.Requested; currentExtent -= block.Extent; }
            return result;
        }

        private nint OnResize(nint heap, uint flags, nint pointer, nuint bytes)
        {
            nint replacement = originalResize!(heap, flags, pointer, bytes);
            reallocations++;
            totalResizeRequested += checked((long)bytes);
            if (replacement == 0 || !live.Remove(pointer, out Block? block))
            { errors.Add("Invalid HeapReAlloc."); return replacement; }
            try
            {
                long requested = checked((long)bytes), extent = HeapExtent(heap, replacement, requested);
                if (!live.TryAdd(replacement, new(block.Id, requested, extent))) errors.Add("Duplicate reallocation address.");
                currentRequested += requested - block.Requested; currentExtent += extent - block.Extent;
                peakRequested = Math.Max(peakRequested, currentRequested);
                peakExtent = Math.Max(peakExtent, currentExtent);
            }
            catch (Exception error) { errors.Add(error.Message); }
            return replacement;
        }

        private static long HeapExtent(nint heap, nint pointer, long requested)
        {
            nuint extent = HeapSize(heap, 0, pointer);
            if (extent == nuint.MaxValue || extent < (nuint)requested) throw new InvalidOperationException("HeapSize failed.");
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
        int header = Marshal.ReadInt32(module + 0x3C) + 24;
        if (Marshal.ReadInt16(module + header) != 0x20B) throw new InvalidOperationException("Expected PE32+.");
        int directory = Marshal.ReadInt32(module + header + 120);
        var result = new Dictionary<string, nint>();
        for (int at = directory; Marshal.ReadInt32(module + at + 12) != 0; at += 20)
        {
            int lookup = Marshal.ReadInt32(module + at), table = Marshal.ReadInt32(module + at + 16);
            if (lookup == 0) throw new InvalidOperationException("PE import names required.");
            for (int i = 0; ; i++)
            {
                long name = Marshal.ReadInt64(module + lookup + 8 * i);
                if (name == 0) break;
                if (name < 0) continue;
                string symbol = Marshal.PtrToStringAnsi(module + checked((int)name) + 2)!;
                if (symbol is "HeapAlloc" or "HeapFree" or "HeapReAlloc") result[symbol] = module + table + 8 * i;
            }
        }
        return result;
    }

    private static void WritePointer(nint slot, nint pointer)
    {
        if (!VirtualProtect(slot, 8, 4, out uint protection)) throw new InvalidOperationException("IAT protection change failed.");
        Marshal.WriteIntPtr(slot, pointer);
        if (!VirtualProtect(slot, 8, protection, out _)) throw new InvalidOperationException("IAT protection restoration failed.");
    }

    [DllImport("kernel32.dll")]
    private static extern nuint HeapSize(nint heap, uint flags, nint pointer);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtect(nint address, nuint size, uint protection, out uint previous);
}
