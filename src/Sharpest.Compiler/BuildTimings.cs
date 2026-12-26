using System.Diagnostics;

namespace Sharpest.Compiler;

public sealed record BuildTimingEntry(string Phase, int? ParentIndex, long StartTicks, long EndTicks,
    long ManagedAllocatedBytes)
{
    public double ElapsedMilliseconds => (EndTicks - StartTicks) * 1000.0 / Stopwatch.Frequency;
}

// One collector per sequential compilation/build. Nested entries overlap; do not sum them.
public sealed class BuildTimings
{
    private readonly long origin = Stopwatch.GetTimestamp();
    private readonly List<BuildTimingEntry> entries = [];
    private int? current;
    private NativeObjectCache? objectCache;
    private readonly List<GenericInstantiationMetrics> genericInstantiations = [];
    private readonly List<string> genericDefinitions = [];

    public BuildTimings() => Entries = entries.AsReadOnly();

    public IReadOnlyList<BuildTimingEntry> Entries { get; }
    public IReadOnlyList<GenericInstantiationMetrics> GenericInstantiations => genericInstantiations.AsReadOnly();
    public IReadOnlyList<GenericDefinitionMetrics> GenericDefinitions => genericDefinitions.Select(definition =>
    {
        var instances = genericInstantiations.Where(i => i.Definition == definition).ToArray();
        return new GenericDefinitionMetrics(definition, instances.Length, instances.Sum(i => i.BindingMilliseconds),
            instances.All(i => i.LlvmIrBytes.HasValue) ? instances.Sum(i => i.LlvmIrBytes!.Value) : null,
            instances.All(i => i.ObjectCodeExtentBytes.HasValue) ? instances.Sum(i => i.ObjectCodeExtentBytes!.Value) : null);
    }).ToArray();
    internal void RecordGenericDefinition(string definition) => genericDefinitions.Add(definition);
    internal void RecordGenericBinding(FunctionSymbol symbol, double milliseconds) => genericInstantiations.Add(new(
        symbol.Id, symbol.FullName[..symbol.FullName.IndexOf('<')], symbol.FullName,
        symbol.TypeArguments.Select(t => t.ToString()).ToArray(), milliseconds));
    internal void RecordGenericIr(string ir) => GenericMetrics.RecordIr(genericInstantiations, ir);
    internal void RecordGenericObject(string path) => GenericMetrics.RecordObject(genericInstantiations, path);
    public long TimestampFrequency => Stopwatch.Frequency;
    public NativeObjectCacheReport Cache => objectCache?.Report ?? NativeObjectCache.Disabled;
    public void TrackObjectCache(NativeObjectCache? cache) => objectCache = cache;

    public IDisposable Measure(string phase)
    {
        var start = Stopwatch.GetTimestamp() - origin;
        var allocated = GC.GetTotalAllocatedBytes(precise: true);
        var index = entries.Count;
        var parent = current;
        entries.Add(new(phase, parent, start, start, 0));
        current = index;
        return new Scope(this, index, parent, allocated);
    }

    private sealed class Scope(BuildTimings owner, int index, int? parent, long allocated) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            var bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
            owner.entries[index] = owner.entries[index] with
            {
                EndTicks = Stopwatch.GetTimestamp() - owner.origin,
                ManagedAllocatedBytes = bytes
            };
            owner.current = parent;
        }
    }
}
