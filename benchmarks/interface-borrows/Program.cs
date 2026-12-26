using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 2) throw new ArgumentException("<native.dll> <inputs.bin>");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.Borrows(Path.GetFullPath(args[0]), args[1])));

static partial class HeapObservation
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Choose(nint a, int n, nint b, int m, int which, int start);

    public static object Borrows(string path, string inputs)
    {
        string identity = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module = NativeLibrary.Load(path);
        try
        {
            var choose = Marshal.GetDelegateForFunctionPointer<Choose>(NativeLibrary.GetExport(module, "choose"));
            var direct = Marshal.GetDelegateForFunctionPointer<Choose>(NativeLibrary.GetExport(module, "direct"));
            var owned = Marshal.GetDelegateForFunctionPointer<BufferKernel>(NativeLibrary.GetExport(module, "owned"));
            _ = choose(0, 0, 0, 0, 2, 0); _ = direct(0, 0, 0, 0, 2, 0); _ = owned(0, 0);
            object calibration;
            var imports = Imports(module);
            using (var observer = new Observer(module))
            {
                var allocate = Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release = Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap = ProcessHeap(), block = allocate(heap, 0, 17);
                if (block == 0 || release(heap, 0, block) == 0) throw new InvalidOperationException("IAT control failed.");
                calibration = observer.BufferResult("iat-control", 17, 0, 0);
            }
            using var reader = new BinaryReader(File.OpenRead(inputs));
            int count = reader.ReadInt32();
            var values = new List<object>();
            for (int index = 0; index < count; index++)
            {
                ushort[] a = ReadUnits(reader), b = ReadUnits(reader);
                int which = reader.ReadInt32(), start = reader.ReadInt32(), expected = reader.ReadInt32();
                var first = GCHandle.Alloc(a, GCHandleType.Pinned); var second = GCHandle.Alloc(b, GCHandleType.Pinned);
                try
                {
                    nint ap = a.Length == 0 ? 0 : first.AddrOfPinnedObject(), bp = b.Length == 0 ? 0 : second.AddrOfPinnedObject();
                    int actual = choose(ap, a.Length, bp, b.Length, which, start);
                    int control = direct(ap, a.Length, bp, b.Length, which, start);
                    if (actual != expected || control != expected) throw new InvalidOperationException($"Case {index} differs.");
                    object? heap = null;
                    if (index % 97 == 0 || index < 16)
                    {
                        using var observer = new Observer(module);
                        int observed = choose(ap, a.Length, bp, b.Length, which, start);
                        if (observed != expected) throw new InvalidOperationException("Observed value differs.");
                        heap = observer.BufferResult("choose", a.Length + b.Length, which, observed);
                    }
                    values.Add(new { Index = index, Actual = actual, Direct = control, Heap = heap });
                }
                finally { second.Free(); first.Free(); }
            }
            int bufferCount = reader.ReadInt32(); var buffers = new List<object>();
            for (int index = 0; index < bufferCount; index++)
            {
                int length = reader.ReadInt32(), seed = reader.ReadInt32(), expected = reader.ReadInt32();
                using var observer = new Observer(module);
                int actual = owned(length, seed);
                if (actual != expected) throw new InvalidOperationException($"Owned {index} differs.");
                buffers.Add(new { Index = index, Length = length, Seed = seed, Actual = actual,
                    Heap = observer.BufferResult("owned", length, seed, actual) });
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidOperationException("Trailing input.");
            if (identity != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())
                throw new InvalidOperationException("Library changed while observing.");
            return new { PrimaryBaseline = "Rust", LibrarySha256 = identity, Calibration = calibration, Values = values, Buffers = buffers };
        }
        finally { NativeLibrary.Free(module); }
    }

    private static ushort[] ReadUnits(BinaryReader reader) =>
        Enumerable.Range(0, reader.ReadInt32()).Select(_ => reader.ReadUInt16()).ToArray();

    [DllImport("kernel32", EntryPoint = "GetProcessHeap")] private static extern nint ProcessHeap();
}
