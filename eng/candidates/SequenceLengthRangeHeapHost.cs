using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

if (args.Length is < 2 or > 3) throw new ArgumentException("<native.dll> <inputs.bin> [into-array]");
bool arrays = args.Length == 3 && args[2] == "into-array";
if (args.Length == 3 && !arrays) throw new ArgumentException("Unknown task.");
Console.WriteLine(JsonSerializer.Serialize(HeapObservation.ListRanges(Path.GetFullPath(args[0]), args[1], arrays)));

static partial class HeapObservation
{
    [DllImport("kernel32", EntryPoint = "GetProcessHeap")]
    private static extern nint ProcessHeap();
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern uint GetModuleFileNameW(nint module, StringBuilder path, uint size);

    public static object ListRanges(string path, string inputs, bool arrays)
    {
        string identity = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        nint module = NativeLibrary.Load(path);
        try
        {
            var actualPath = new StringBuilder(32768);
            if (GetModuleFileNameW(module, actualPath, 32768) == 0 ||
                !string.Equals(Path.GetFullPath(actualPath.ToString()), path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Actual loaded module differs.");
            string[] names = arrays ? ["full", "spare", "entries"] : ["prefix", "grow"];
            var addresses = names.Select(name => NativeLibrary.GetExport(module, name)).ToArray();
            var kernels = addresses.Select(address => Marshal.GetDelegateForFunctionPointer<BufferKernel>(address)).ToArray();
            foreach (var kernel in kernels) _ = kernel(0, 0);
            object calibration;
            using (var observer = new Observer(module))
            {
                var imports = Imports(module);
                var allocate = Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
                var release = Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
                nint heap = ProcessHeap(), block = allocate(heap, 0, 17);
                if (block == 0 || release(heap, 0, block) == 0) throw new InvalidOperationException("IAT control failed.");
                calibration = observer.BufferResult("iat-control", 17, 0, 0);
            }
            using var reader = new BinaryReader(File.OpenRead(inputs));
            int total = reader.ReadInt32();
            if (total != names.Length * 120) throw new InvalidDataException("Complete task matrix required.");
            var rows = new List<object>();
            for (int index = 0; index < total; index++)
            {
                int export = reader.ReadInt32(), count = reader.ReadInt32(), seed = reader.ReadInt32();
                if (export < 0 || export >= names.Length) throw new InvalidDataException("Unknown export.");
                int expected = arrays ? IntoArrayProbe.Oracle(names[export], count, seed) : ListProbe.Oracle(names[export], count, seed);
                int unobserved = kernels[export](count, seed);
                using var observer = new Observer(module);
                int actual = kernels[export](count, seed);
                if (actual != expected || unobserved != expected) throw new InvalidOperationException("Complete task result differs.");
                rows.Add(new { Case = index, Export = names[export], Count = count, Seed = seed, Unobserved = unobserved,
                    Heap = observer.BufferResult(names[export], count, seed, actual) });
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Trailing input.");
            if (identity != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant())
                throw new InvalidOperationException("Module changed.");
            return new { PrimaryBaseline = "Rust", Runtime = Environment.Version.ToString(), LibrarySha256 = identity,
                Path = actualPath.ToString(), Base = (long)module,
                Exports = names.Select((name, index) => new { Name = name, Address = (long)addresses[index] }),
                Calibration = calibration, Rows = rows };
        }
        finally { NativeLibrary.Free(module); }
    }
}
