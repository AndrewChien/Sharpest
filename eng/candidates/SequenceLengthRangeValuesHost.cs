using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

const int Guard = 0x5A5A5A5A;
if (args is ["self-test"])
{
    int[] values = [2, 7, 24];
    int[] baseline = Enumerable.Repeat(Guard, values.Length + 5 + 8).ToArray();
    values.CopyTo(baseline, 4);
    var rejected = new List<string>();
    foreach (string label in new[] { "value", "order", "length", "slack", "guard", "short-write", "return" })
    {
        int[] expected = (int[])baseline.Clone();
        int[] changed = (int[])expected.Clone();
        int actual = 123;
        switch (label)
        {
            case "value": changed[5] ^= 128; break;
            case "order": (changed[5], changed[6]) = (changed[6], changed[5]); break;
            case "length": changed[4]++; break;
            case "slack": changed[4 + values.Length] = 0; break;
            case "guard": changed[^1] = 0; break;
            case "short-write": expected = Enumerable.Repeat(Guard, changed.Length).ToArray(); actual = -1; break;
            case "return": actual++; break;
        }
        if (Error(actual, changed, label == "short-write" ? -1 : 123, expected) is null)
            throw new InvalidOperationException("Missed control: " + label);
        rejected.Add(label);
    }
    Console.WriteLine(JsonSerializer.Serialize(new { Success = true, Runtime = Environment.Version.ToString(), Rejected = rejected }));
    return 0;
}
bool observed = args.Length == 4 && args[3] == "heap";
if (args.Length != 3 && !observed) throw new ArgumentException("<library> <cases.json> <lists|into-array> [heap]");
string path = Path.GetFullPath(args[0]);
string identity = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
Input[] inputs = JsonSerializer.Deserialize<Input[]>(File.ReadAllText(args[1]))!;
nint module = NativeLibrary.Load(path);
try
{
    string actualPath = HeapObservation.ValuesModulePath(module);
    if (!string.Equals(actualPath, path, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Loaded module path differs.");
    string[] names = args[2] == "lists" ? ["prefix", "grow"] : args[2] == "into-array" ? ["full", "spare", "entries"] : throw new ArgumentException("kind");
    var addresses = names.ToDictionary(n => n, n => NativeLibrary.GetExport(module, n));
    var functions = addresses.ToDictionary(p => p.Key, p => Marshal.GetDelegateForFunctionPointer<Probe>(p.Value));
    object? calibration = observed ? HeapObservation.ValuesCalibration(module) : null;
    var rows = new List<object>();
    for (int ci = 0; ci < inputs.Length; ci++)
    {
        Input c = inputs[ci];
        int[] values = Values(c);
        foreach (int capacity in new[] { 0, values.Length - 1, values.Length, values.Length + 5 }.Distinct())
        {
            int[] buffer = Enumerable.Repeat(Guard, capacity + 8).ToArray();
            int[] expected = (int[])buffer.Clone();
            bool enough = capacity >= values.Length;
            if (enough) values.CopyTo(expected, 4);
            int expectedReturn = enough ? Fold(c.Name, values) : -1;
            var pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            int actual;
            object? heap = null;
            nint address = pinned.AddrOfPinnedObject() + 16;
            try
            {
                if (observed)
                    (actual, heap) = HeapObservation.ValuesCall(module, c.Name, c.Count, c.Seed,
                        () => functions[c.Name](c.Count, c.Seed, address, capacity));
                else actual = functions[c.Name](c.Count, c.Seed, address, capacity);
            }
            finally { pinned.Free(); }
            string? failure = Error(actual, buffer, expectedReturn, expected);
            if (failure is not null)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    Success = false, Failure = failure, Case = ci, c.Name, c.Count, c.Seed, Capacity = capacity,
                    Actual = actual, ExpectedReturn = expectedReturn, Buffer = buffer, ExpectedBuffer = expected,
                    OriginalFold = Fold(c.Name, values), MutatedFold = enough ? Fold(c.Name, buffer.Skip(4).Take(values.Length).ToArray()) : -1
                }));
                return 2;
            }
            rows.Add(new { Case = ci, c.Name, c.Count, c.Seed, Capacity = capacity, Actual = actual, Address = (long)address, Buffer = buffer, Heap = heap });
        }
    }
    if (identity != Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))) throw new InvalidOperationException("Module changed.");
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        Success = true, PrimaryBaseline = "Rust", Runtime = Environment.Version.ToString(), Pid = Environment.ProcessId,
        Path = actualPath, LibrarySha256 = identity, Base = (long)module, Observed = observed, Calibration = calibration,
        Exports = addresses.ToDictionary(p => p.Key, p => (long)p.Value), Rows = rows
    }));
    return 0;
}
finally { NativeLibrary.Free(module); }

static string? Error(int actual, int[] buffer, int expectedReturn, int[] expected) =>
    actual != expectedReturn ? "return" : !buffer.SequenceEqual(expected) ? "full-values" : null;

static int[] Values(Input c)
{
    int count = Math.Max(0, c.Count);
    if (c.Name is "prefix" or "spare" or "entries") count = Math.Min(count, c.Seed & 15);
    bool entries = c.Name is "grow" or "entries";
    int[] values = new int[1 + count * (entries ? 3 : 1)];
    values[0] = count;
    for (int i = 0; i < count; i++)
    {
        int value = unchecked(c.Seed + 17 * i) & 65535;
        if (entries)
        {
            values[1 + 3 * i] = value;
            values[2 + 3 * i] = (value + 1) & 65535;
            values[3 + 3 * i] = (value + 2) & 65535;
        }
        else values[1 + i] = value;
    }
    return values;
}

static int Fold(string name, int[] values)
{
    long sum = 0;
    if (name is "grow" or "entries")
        for (int i = 1; i < values.Length; i += 3) sum += values[i] + 3L * values[i + 1] + values[i + 2];
    else
        for (int i = 1; i < values.Length; i++) sum += (long)i * values[i];
    return (int)((512 * sum + 83 + values[0]) & 65535);
}

record Input(string Name, int Count, int Seed);
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int Probe(int count, int seed, nint output, int capacity);
