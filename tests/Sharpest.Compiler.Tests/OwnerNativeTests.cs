using System.Runtime.InteropServices;
using Xunit;

namespace Sharpest.Compiler.Tests;

public sealed class OwnerNativeTests
{
    [WindowsTheory]
    [MemberData(nameof(OwnerCases.Native), MemberType = typeof(OwnerCases))]
    [MemberData(nameof(BorrowCases.Native), MemberType = typeof(BorrowCases))]
    [MemberData(nameof(TwoPhaseBorrowCases.Native), MemberType = typeof(TwoPhaseBorrowCases))]
    [MemberData(nameof(RecursiveOwnerCases.Native), MemberType = typeof(RecursiveOwnerCases))]
    [MemberData(nameof(OwnedStructCases.Native), MemberType = typeof(OwnedStructCases))]
    [MemberData(nameof(FieldMoveCases.Native), MemberType = typeof(FieldMoveCases))]
    [MemberData(nameof(FieldAssignmentCases.Native), MemberType = typeof(FieldAssignmentCases))]
    [MemberData(nameof(AssignmentExpressionCases.Native), MemberType = typeof(AssignmentExpressionCases))]
    [MemberData(nameof(RefLocalCases.Native), MemberType = typeof(RefLocalCases))]
    [MemberData(nameof(BorrowReturnCases.Native), MemberType = typeof(BorrowReturnCases))]
    [MemberData(nameof(MultiSourceBorrowCases.Native), MemberType = typeof(MultiSourceBorrowCases))]
    [MemberData(nameof(ConditionalRefCases.Native), MemberType = typeof(ConditionalRefCases))]
    [MemberData(nameof(ConditionalViewCases.Native), MemberType = typeof(ConditionalViewCases))]
    [MemberData(nameof(BorrowRestorationCases.Native), MemberType = typeof(BorrowRestorationCases))]
    [MemberData(nameof(BorrowProjectionCases.Native), MemberType = typeof(BorrowProjectionCases))]
    [MemberData(nameof(ArrayCases.Native), MemberType = typeof(ArrayCases))]
    [MemberData(nameof(OwnedArrayCases.Native), MemberType = typeof(OwnedArrayCases))]
    [MemberData(nameof(SpanCases.Native), MemberType = typeof(SpanCases))]
    [MemberData(nameof(ListCases.Native), MemberType = typeof(ListCases))]
    [MemberData(nameof(IntoArrayCases.Native), MemberType = typeof(IntoArrayCases))]
    [MemberData(nameof(IterationCases.Native), MemberType = typeof(IterationCases))]
    [MemberData(nameof(BorrowedIterationCases.Native), MemberType = typeof(BorrowedIterationCases))]
    public async Task Native_owner_programs_match_reference(string name, string source, int expected, int allocations, bool optimize)
    {
        _ = allocations;
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        using var directory = new TestDirectory();
        var build = await NativeBuild.BuildAsync(compilation, Path.Combine(directory.Path, name + ".exe"), optimize);
        var result = await ProcessRunner.RunAsync(build.ExecutablePath, [], TimeSpan.FromSeconds(10));
        Assert.Equal(expected, result.ExitCode);
        Assert.Empty(result.StandardError);
    }

    [WindowsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Actual_heap_events_match_independent_Hir_resource_execution(bool optimize)
    {
        var toolchain = NativeToolchain.Discover();
        foreach (var test in ObservedPrograms())
        {
            var name = (string)test[0];
            var compilation = FrontendTests.Compile((string)test[1]);
            Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
            var reference = compilation.InterpretWithResources();
            Assert.Equal((int)test[2], reference.ExitCode);
            Assert.Equal((int)test[3], reference.AllocationCount);
            var original = compilation.EmitLibraryLlvm([new("run", compilation.Hir!.EntryPoint!.FullName)]);
            var ir = Instrument(original);
            using var directory = new TestDirectory();
            var objectPath = Path.Combine(directory.Path, "observed.obj");
            var libraryPath = Path.Combine(directory.Path, "observed.dll");
            NativeLlvm.EmitObject(ir, objectPath, optimize, compilation.Lir!.Types);
            var link = await ProcessRunner.RunAsync(toolchain.LinkerPath,
                ["/nologo", "/machine:x64", "/dll", "/noentry", "/nodefaultlib", $"/out:{libraryPath}",
                    objectPath, toolchain.Kernel32Path, "/export:run=sharpest_export_run",
                    "/export:set_observer=sharpest_test_set_observer"]);
            Assert.True(link.ExitCode == 0, link.StandardOutput + link.StandardError);
            var live = new Dictionary<nint, (int Id, string Type, ulong Size)>();
            var events = new List<string>();
            var errors = new List<string>();
            var count = 0;
            var peak = 0;
            long liveBytes = 0, totalBytes = 0, peakBytes = 0;
            var payloadTypes = compilation.Hir.Types.Where(t => !t.IsStruct && !t.IsStatic)
                .ToDictionary(t => (ulong)TargetLayout.GetObjectPayload(t).Size, t => t.FullName);
            // Never throw through a native callback; report errors after control returns.
            Observer observer = (kind, pointer, sizeOrSuccess) =>
            {
                if (kind == 0)
                {
                    var type = payloadTypes.GetValueOrDefault(sizeOrSuccess, "unexpected");
                    if (type == "unexpected" || pointer == 0) errors.Add($"invalid allocation: {sizeOrSuccess}");
                    var resource = (++count, type, sizeOrSuccess);
                    if (!live.TryAdd(pointer, resource)) errors.Add("allocation aliases a live object");
                    events.Add($"allocate:{type}#{resource.Item1}");
                    peak = Math.Max(peak, live.Count);
                    liveBytes += (long)sizeOrSuccess;
                    totalBytes += (long)sizeOrSuccess;
                    peakBytes = Math.Max(peakBytes, liveBytes);
                }
                else
                {
                    if (sizeOrSuccess == 0) errors.Add("HeapFree failed");
                    if (live.Remove(pointer, out var resource))
                    {
                        events.Add($"drop:{resource.Type}#{resource.Id}");
                        liveBytes -= (long)resource.Size;
                    }
                    else errors.Add("free of an unowned pointer");
                }
            };
            var handle = NativeLibrary.Load(libraryPath);
            try
            {
                var setObserver = Marshal.GetDelegateForFunctionPointer<SetObserver>(NativeLibrary.GetExport(handle, "set_observer"));
                setObserver(Marshal.GetFunctionPointerForDelegate(observer));
                var run = Marshal.GetDelegateForFunctionPointer<Run>(NativeLibrary.GetExport(handle, "run"));
                Assert.Equal(reference.ExitCode, run());
                Assert.True(errors.Count == 0, $"{name}: {string.Join(", ", errors)}");
                Assert.Empty(live);
                Assert.Equal(reference.AllocationCount, count);
                Assert.Equal(reference.PeakLiveObjects, peak);
                Assert.Equal(0, liveBytes);
                Assert.Equal(reference.TotalAllocatedPayloadBytes, totalBytes);
                Assert.Equal(reference.PeakLivePayloadBytes, peakBytes);
                Assert.Equal(reference.Events, events);
            }
            finally
            {
                NativeLibrary.Free(handle);
                GC.KeepAlive(observer);
            }
        }
    }

    private static IEnumerable<object[]> ObservedPrograms()
    {
        foreach (var test in OwnerCases.All().Concat(BorrowCases.All()).Concat(TwoPhaseBorrowCases.All()).Concat(RecursiveOwnerCases.All()).Concat(OwnedStructCases.All()).Concat(FieldMoveCases.All()).Concat(FieldAssignmentCases.All()).Concat(AssignmentExpressionCases.All()).Concat(RefLocalCases.All()).Concat(BorrowReturnCases.All())) yield return test;
        var kernel=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"TestInputs","OwnedObjectKernels.sp"));
        yield return ["borrowed-kernel",kernel+"\npublic static class ResourceEntry { public static int Main() => Kernels.Borrowed(4,7); }",16039,4];
        yield return ["nested-kernel",kernel+"\npublic static class ResourceEntry { public static int Main() => Kernels.Nested(4,7); }",53985,16];
        yield return ["inline-owned-kernel",kernel+"\npublic static class ResourceEntry { public static int Main() => Kernels.InlineOwned(4,7); }",53985,12];
        yield return ["partial-owned-kernel",kernel+"\npublic static class ResourceEntry { public static int Main() => Kernels.PartialOwned(4,7); }",52385,8];
        yield return ["transfer-owned-kernel",kernel+"\npublic static class ResourceEntry { public static int Main() => Kernels.TransferOwned(4,7); }",27707,8];
    }

    internal static string Instrument(string ir)
    {
        const string allocation = "  ret ptr %object";
        const string release = "  %freed = call i32 @HeapFree(ptr %heap, i32 0, ptr %object)";
        Assert.Contains(allocation, ir);
        Assert.Contains(release, ir);
        // Observed allocations have visible effects and are no longer elidable allocator calls.
        ir = ir.Replace("allockind(\"alloc,zeroed\") \"alloc-family\"=\"sharpest_alloc\"", "")
            .Replace("allockind(\"alloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"", "")
            .Replace("allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\"", "")
            .Replace("allockind(\"free\") \"alloc-family\"=\"sharpest_alloc\"", "")
            .Replace("ptr allocptr %object", "ptr %object");
        ir = ir.Replace("  %resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)", """
              %before = load ptr, ptr @sharpest_test_observer
              call void %before(i32 3, ptr %object, i64 %size)
              %resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)
            """).Replace("  ret ptr %resized", """
              %after = load ptr, ptr @sharpest_test_observer
              call void %after(i32 4, ptr %resized, i64 %size)
              ret ptr %resized
            """);
        return ir.Replace(allocation, """
              %observer = load ptr, ptr @sharpest_test_observer
              call void %observer(i32 0, ptr %object, i64 %size)
              ret ptr %object
            """).Replace(release, """
              %freed = call i32 @HeapFree(ptr %heap, i32 0, ptr %object)
              %observer = load ptr, ptr @sharpest_test_observer
              %success = zext i32 %freed to i64
              call void %observer(i32 1, ptr %object, i64 %success)
            """) + """
            @sharpest_test_observer = internal global ptr null
            define void @sharpest_test_set_observer(ptr %callback) {
              store ptr %callback, ptr @sharpest_test_observer
              ret void
            }
            """;
    }

    [WindowsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Non_escaping_owned_objects_can_be_eliminated_in_release(bool optimize, bool nested)
    {
        var source = nested
            ? RecursiveOwnerCases.Source("Node n=Make(7); n.Child=new() { Value=9 }; return n.Child.Value;")
            : OwnerCases.Source("Node n=Make(7); n=Pass(n); return n.Value;");
        var compilation = FrontendTests.Compile(source);
        Assert.True(compilation.Success, string.Join("\n", compilation.Diagnostics));
        var input = compilation.EmitLlvm();
        Assert.Contains("allocsize(0) allockind(\"alloc,zeroed\")", input);
        Assert.Contains("allocptr %object", input);
        using var directory = new TestDirectory();
        var codegenPath = Path.Combine(directory.Path, "objects.codegen.ll");
        NativeLlvm.EmitObject(input, Path.Combine(directory.Path, "objects.obj"), optimize, compilation.Lir!.Types, codegenPath);
        var codegen = File.ReadAllText(codegenPath);
        if (optimize)
        {
            Assert.DoesNotContain("@HeapAlloc", codegen);
            Assert.DoesNotContain("@HeapFree", codegen);
            Assert.DoesNotContain("alloca", codegen);
        }
        else
        {
            Assert.Contains("@HeapAlloc", codegen);
            Assert.Contains("@HeapFree", codegen);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Observer(int kind, nint pointer, ulong sizeOrSuccess);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetObserver(nint callback);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Run();
}
