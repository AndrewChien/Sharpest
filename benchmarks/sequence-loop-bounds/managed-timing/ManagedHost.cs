using System.Buffers;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

if (args.Length != 7) throw new ArgumentException("<carrier> <sharpest.dll> <rust.dll> <inputs.bin> <process-index> <load-order> <new-record.bin>");
var carrier = args[0];
var sharpestPath = Path.GetFullPath(args[1]);
var rustPath = Path.GetFullPath(args[2]);
var inputPath = Path.GetFullPath(args[3]);
var processIndex = int.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
var loadOrder = int.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture);
var recordPath = Path.GetFullPath(args[6]);
if (carrier is not ("jit-pgo" or "nativeaot") || processIndex is < 0 or >= 7 || loadOrder != processIndex % 2)
    throw new ArgumentOutOfRangeException(nameof(args));

var cases = ReadInputs(inputPath);
if (cases.Length != 36) throw new InvalidDataException("Expected all 36 sequence cases.");
var modules = new nint[2];
try
{
    foreach (int side in loadOrder == 0 ? new[] { 0, 1 } : new[] { 1, 0 })
        modules[side] = NativeLibrary.Load(side == 0 ? sharpestPath : rustPath);
    var addresses = new nint[2, 6];
    string[] names = ["forward", "reverse", "countdown", "span_reverse", "span_countdown", "control"];
    for (int side = 0; side < 2; side++)
        for (int export = 0; export < names.Length; export++)
            addresses[side, export] = NativeLibrary.GetExport(modules[side], names[export]);

    var outputs = cases.Select(c => new int[c.Calls]).ToArray();
    for (int warmup = 0; warmup < 8; warmup++)
        for (int ci = 0; ci < cases.Length; ci++)
            for (int side = 0; side < 4; side++)
            {
                RunBatch(side, cases[ci], outputs[ci], addresses);
                Check(outputs[ci], cases[ci].Expected);
            }

    long totalAllocatedBefore = GC.GetTotalAllocatedBytes(precise: false);
    long initialPauseTicks = GC.GetTotalPauseDuration().Ticks;
    int initialGen0 = GC.CollectionCount(0), initialGen1 = GC.CollectionCount(1), initialGen2 = GC.CollectionCount(2);
    using var process = Process.GetCurrentProcess();
    var metadata = new Metadata(carrier, processIndex, loadOrder, Environment.ProcessId,
        Environment.Version.ToString(), RuntimeInformation.FrameworkDescription,
        RuntimeInformation.ProcessArchitecture.ToString(), GCSettings.IsServerGC,
        Stopwatch.Frequency, GC.GetTotalPauseDuration().Ticks,
        process.StartTime.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture),
        Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
        Environment.GetEnvironmentVariable("DOTNET_TieredPGO"), Environment.GetEnvironmentVariable("DOTNET_ReadyToRun"),
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sharpestPath))).ToLowerInvariant(),
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(rustPath))).ToLowerInvariant());
    using var file = new BinaryWriter(new FileStream(recordPath, FileMode.CreateNew, FileAccess.Write, FileShare.None));
    file.Write("LOOPNET1"u8);
    byte[] metadataBytes = JsonSerializer.SerializeToUtf8Bytes(metadata, MetadataJsonContext.Default.Metadata);
    file.Write(metadataBytes.Length);
    file.Write(metadataBytes);

    uint state = 0x7A11C0DEu + (uint)processIndex;
    int rows = 0;
    for (int sample = 0; sample < 12; sample++)
        foreach (int ci in Shuffle(cases.Length, ref state))
            foreach (int side in Shuffle(4, ref state))
            {
                var c = cases[ci];
                var values = outputs[ci];
                long allocatedBefore = GC.GetTotalAllocatedBytes(precise: false);
                long pauseBefore = GC.GetTotalPauseDuration().Ticks;
                int gen0Before = GC.CollectionCount(0), gen1Before = GC.CollectionCount(1), gen2Before = GC.CollectionCount(2);
                long start = Stopwatch.GetTimestamp();
                RunBatch(side, c, values, addresses);
                long end = Stopwatch.GetTimestamp();
                long allocated = GC.GetTotalAllocatedBytes(precise: false) - allocatedBefore;
                long pause = GC.GetTotalPauseDuration().Ticks - pauseBefore;
                int gen0 = GC.CollectionCount(0) - gen0Before, gen1 = GC.CollectionCount(1) - gen1Before, gen2 = GC.CollectionCount(2) - gen2Before;
                Check(values, c.Expected);
                file.Write(ci); file.Write(sample); file.Write(side); file.Write(c.Calls);
                file.Write(start); file.Write(end); file.Write(allocated); file.Write(pause);
                file.Write(gen0); file.Write(gen1); file.Write(gen2);
                file.Write(1); file.Write(c.Expected); file.Write(c.Calls);
                rows++;
            }
    file.Write("OUTRTEND"u8);
    file.Write(rows);
    file.Write(Stopwatch.GetTimestamp());
    file.Write(GC.GetTotalAllocatedBytes(precise: false) - totalAllocatedBefore);
    file.Write(GC.CollectionCount(0) - initialGen0);
    file.Write(GC.CollectionCount(1) - initialGen1);
    file.Write(GC.CollectionCount(2) - initialGen2);
    file.Write(GC.GetTotalPauseDuration().Ticks - initialPauseTicks);
    if (Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(sharpestPath))).ToLowerInvariant() != metadata.SharpestSha256 ||
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(rustPath))).ToLowerInvariant() != metadata.RustSha256)
        throw new InvalidDataException("A native library changed during measurement.");
}
finally
{
    foreach (nint module in modules) if (module != 0) NativeLibrary.Free(module);
}

static InputCase[] ReadInputs(string path)
{
    using var reader = new BinaryReader(File.OpenRead(path));
    int count = reader.ReadInt32();
    var result = new InputCase[count];
    for (int i = 0; i < count; i++)
    {
        int export = reader.ReadInt32(), first = reader.ReadInt32(), seed = reader.ReadInt32(), flag = reader.ReadInt32();
        int calls = reader.ReadInt32(), expected = reader.ReadInt32();
        if (export is < 0 or >= 6 || flag != 0 || calls is < 1 or > 262144) throw new InvalidDataException("Invalid input row.");
        result[i] = new InputCase(export, first, seed, calls, expected);
    }
    if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Trailing input bytes.");
    return result;
}

static unsafe void RunBatch(int side, InputCase c, int[] output, nint[,] addresses)
{
    if (side < 2)
    {
        nint address = addresses[side, c.Export];
        var kernel = (delegate* unmanaged[Cdecl]<int, int, int>)address;
        for (int i = 0; i < output.Length; i++) output[i] = kernel(c.First, c.Seed);
        return;
    }
    if (side == 2)
        switch (c.Export)
        {
            case 0: for (int i = 0; i < output.Length; i++) output[i] = Api.Forward(c.First, c.Seed); return;
            case 1: for (int i = 0; i < output.Length; i++) output[i] = Api.Reverse(c.First, c.Seed); return;
            case 2: for (int i = 0; i < output.Length; i++) output[i] = Api.Countdown(c.First, c.Seed); return;
            case 3: for (int i = 0; i < output.Length; i++) output[i] = Api.SpanReverse(c.First, c.Seed); return;
            case 4: for (int i = 0; i < output.Length; i++) output[i] = Api.SpanCountdown(c.First, c.Seed); return;
            case 5: for (int i = 0; i < output.Length; i++) output[i] = Api.Control(c.First, c.Seed); return;
            default: throw new ArgumentOutOfRangeException(nameof(c.Export));
        }
    else
        switch (c.Export)
        {
            case 0: for (int i = 0; i < output.Length; i++) output[i] = PooledForward(c.First, c.Seed); return;
            case 1: for (int i = 0; i < output.Length; i++) output[i] = PooledReverse(c.First, c.Seed); return;
            case 2: for (int i = 0; i < output.Length; i++) output[i] = PooledCountdown(c.First, c.Seed); return;
            case 3: for (int i = 0; i < output.Length; i++) output[i] = PooledSpanReverse(c.First, c.Seed); return;
            case 4: for (int i = 0; i < output.Length; i++) output[i] = PooledSpanCountdown(c.First, c.Seed); return;
            case 5: for (int i = 0; i < output.Length; i++) output[i] = PooledControl(c.First, c.Seed); return;
            default: throw new ArgumentOutOfRangeException(nameof(c.Export));
        }
}

static char[] RentAndFill(int length, int seed)
{
    char[] values = ArrayPool<char>.Shared.Rent(length);
    for (int i = 0; i < length; i++) values[i] = (char)(seed + i * 31);
    return values;
}

static int PooledForward(int length, int seed)
{
    char[] values = RentAndFill(length, seed);
    int result = length;
    for (int i = 0; i < length; i++) result = (result * 31) ^ values[i];
    ArrayPool<char>.Shared.Return(values);
    return result;
}

static int PooledReverse(int length, int seed)
{
    char[] values = RentAndFill(length, seed);
    int result = length;
    for (int i = length - 1; i >= 0; i--) result = (result * 31) ^ values[i];
    ArrayPool<char>.Shared.Return(values);
    return result;
}

static int PooledCountdown(int length, int seed)
{
    char[] values = RentAndFill(length, seed);
    int result = length;
    for (int i = length; i > 0; i--) result = (result * 31) ^ values[length - i];
    ArrayPool<char>.Shared.Return(values);
    return result;
}

static int PooledSpanReverse(int length, int seed)
{
    char[] values = RentAndFill(length, seed);
    ReadOnlySpan<char> span = values.AsSpan(0, length);
    int result = length;
    for (int i = 0; i < span.Length; i++) result = (result * 31) ^ span[^(i + 1)];
    ArrayPool<char>.Shared.Return(values);
    return result;
}

static int PooledSpanCountdown(int length, int seed)
{
    char[] values = RentAndFill(length, seed);
    ReadOnlySpan<char> span = values.AsSpan(0, length);
    int result = length;
    for (int i = span.Length; i > 0; i--) result = (result * 31) ^ span[^i];
    ArrayPool<char>.Shared.Return(values);
    return result;
}

static int PooledControl(int length, int seed)
{
    char[] values = RentAndFill(length, seed);
    ReadOnlySpan<char> span = values.AsSpan(0, length);
    int result = length;
    for (int i = 0; i < span.Length; i++) result = (result * 31) ^ Read(span, i);
    ArrayPool<char>.Shared.Return(values);
    return result;
}

[MethodImpl(MethodImplOptions.NoInlining)]
static char Read(ReadOnlySpan<char> values, int index) => values[index];

static void Check(int[] values, int expected)
{
    foreach (int value in values) if (value != expected) throw new InvalidDataException("A complete output batch differs from its oracle.");
}

static int[] Shuffle(int count, ref uint state)
{
    var values = Enumerable.Range(0, count).ToArray();
    for (int i = count - 1; i > 0; i--)
    {
        state = unchecked(state * 1664525u + 1013904223u);
        int j = (int)(state % (uint)(i + 1));
        (values[i], values[j]) = (values[j], values[i]);
    }
    return values;
}

internal sealed record InputCase(int Export, int First, int Seed, int Calls, int Expected);
internal sealed record Metadata(string Carrier, int ProcessIndex, int LoadOrder, int Pid, string RuntimeVersion,
    string FrameworkDescription, string Architecture, bool ServerGc, long Frequency, long InitialPauseTicks,
    string ProcessStartedUtc, string? TieredCompilation, string? TieredPgo, string? ReadyToRun,
    string SharpestSha256, string RustSha256);

[JsonSourceGenerationOptions]
[JsonSerializable(typeof(Metadata))]
internal partial class MetadataJsonContext : JsonSerializerContext;
