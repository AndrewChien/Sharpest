using System.Runtime.InteropServices;
using System.Text;

static partial class HeapObservation
{
    [DllImport("kernel32", EntryPoint = "GetProcessHeap")]
    private static extern nint ValuesProcessHeap();
    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern uint GetModuleFileNameW(nint module, StringBuilder path, uint size);

    public static string ValuesModulePath(nint module)
    {
        var path = new StringBuilder(32768);
        uint length = GetModuleFileNameW(module, path, 32768);
        if (length == 0 || length >= 32768) throw new InvalidOperationException("Module path unavailable.");
        return Path.GetFullPath(path.ToString());
    }

    private static Dictionary<string, long[]> ValuesIat(nint module) => Imports(module).ToDictionary(
        p => p.Key, p => new[] { (long)p.Value, (long)Marshal.ReadIntPtr(p.Value) });

    public static (int Output, object Heap) ValuesCall(nint module, string name, int count, int seed, Func<int> call)
    {
        var before = ValuesIat(module);
        Dictionary<string, long[]> active;
        object counters;
        int output;
        using (var observer = new Observer(module))
        {
            active = ValuesIat(module);
            if (before.Count != active.Count || before.Any(p => !active.TryGetValue(p.Key, out var v) ||
                p.Value[0] != v[0] || p.Value[1] == v[1])) throw new InvalidOperationException("IAT observation inactive.");
            output = call();
            counters = observer.BufferResult(name, count, seed, output);
        }
        var after = ValuesIat(module);
        if (before.Count != after.Count || before.Any(p => !after.TryGetValue(p.Key, out var v) || !p.Value.SequenceEqual(v)))
            throw new InvalidOperationException("IAT restoration differs.");
        return (output, new { Before = before, Active = active, After = after, Counters = counters });
    }

    public static object ValuesCalibration(nint module)
    {
        var result = ValuesCall(module, "iat-alloc-resize-free", 17, 31, () =>
        {
            var imports = Imports(module);
            var allocate = Marshal.GetDelegateForFunctionPointer<Allocate>(Marshal.ReadIntPtr(imports["HeapAlloc"]));
            var resize = Marshal.GetDelegateForFunctionPointer<Resize>(Marshal.ReadIntPtr(imports["HeapReAlloc"]));
            var release = Marshal.GetDelegateForFunctionPointer<Release>(Marshal.ReadIntPtr(imports["HeapFree"]));
            nint heap = ValuesProcessHeap(), block = allocate(heap, 0, 17);
            if (block == 0) throw new InvalidOperationException("Calibration allocation failed.");
            nint resized = resize(heap, 0, block, 31);
            if (resized == 0)
            {
                _ = release(heap, 0, block);
                throw new InvalidOperationException("Calibration resize failed.");
            }
            if (release(heap, 0, resized) == 0) throw new InvalidOperationException("Calibration release failed.");
            return 0;
        });
        return result.Heap;
    }
}
