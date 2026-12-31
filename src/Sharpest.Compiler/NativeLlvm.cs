using System.Runtime.InteropServices;
using System.Text;

namespace Sharpest.Compiler;

public static partial class NativeLlvm
{
    private const string Library = "libLLVM";
    private const string LoopCleanupPasses = "function(loop-mssa(simple-loop-unswitch<nontrivial>),instsimplify,correlated-propagation,simplifycfg,loop(loop-deletion))";
    private static readonly Lazy<bool> Initialized = new(Initialize);

    public static void EmitObject(string llvmIr, string outputPath, bool optimize,
        IReadOnlyList<TypeSymbol>? types = null, string? codegenIrPath = null, BuildTimings? timings = null,
        NativeObjectCache? cache = null)
    {
        cache?.Reset();
        timings?.TrackObjectCache(cache);
        using (timings?.Measure("llvm.initialize")) _ = Initialized.Value;
        var context = LLVMContextCreate();
        nint module = 0;
        nint machine = 0;
        nint error;
        try
        {
            using (timings?.Measure("llvm.parse-verify"))
            {
                var bytes = Encoding.UTF8.GetBytes(llvmIr);
                var buffer = LLVMCreateMemoryBufferWithMemoryRangeCopy(bytes, (nuint)bytes.Length, "sharpest.ll");
                // LLVMParseIRInContext takes ownership of the memory buffer, including on failure.
                if (LLVMParseIRInContext(context, buffer, out module, out error) != 0)
                    throw new InvalidOperationException($"LLVM IR 解析失败：{TakeMessage(error)}");
                if (LLVMVerifyModule(module, 2, out error) != 0)
                    throw new InvalidOperationException($"LLVM IR 验证失败：{TakeMessage(error)}");
                if (error != 0) LLVMDisposeMessage(error);
            }
            const string triple = "x86_64-pc-windows-msvc";
            var cpu = Environment.GetEnvironmentVariable("SHARPEST_TARGET_CPU") ?? "x86-64";
            var features = Environment.GetEnvironmentVariable("SHARPEST_TARGET_FEATURES") ?? "";
            var requestedPasses = optimize ? Environment.GetEnvironmentVariable("SHARPEST_LLVM_PASSES") : null;
            using (timings?.Measure("llvm.target-layout"))
            {
                if (LLVMGetTargetFromTriple(triple, out var target, out error) != 0)
                    throw new InvalidOperationException(TakeMessage(error));
                // Match the O2 pass pipeline's default machine-code optimization level.
                machine = LLVMCreateTargetMachine(target, triple, cpu, features, optimize ? 2 : 0, 0, 0);
                if (machine == 0) throw new InvalidOperationException("LLVM 无法创建 x86-64 目标机器。");
                var layout = LLVMCreateTargetDataLayout(machine);
                try
                {
                    LLVMSetModuleDataLayout(module, layout);
                    if (types is not null) ValidateLayouts(context, layout, types);
                }
                finally { LLVMDisposeTargetData(layout); }
            }
            if (cache is not null)
            {
                using var lookupTiming = timings?.Measure("native.cache.lookup");
                if (cache.TryRestore(llvmIr, optimize, cpu, features, requestedPasses, outputPath, codegenIrPath)) return;
            }
            if (optimize)
            {
                using var optimizationTiming = timings?.Measure("llvm.optimize");
                var options = LLVMCreatePassBuilderOptions();
                try
                {
                    var passes = requestedPasses ?? "default<O2>";
                    var passError = LLVMRunPasses(module, passes, machine, options);
                    if (passError != 0)
                    {
                        var message = LLVMGetErrorMessage(passError);
                        try { throw new InvalidOperationException($"LLVM 优化失败：{Marshal.PtrToStringUTF8(message)}"); }
                        finally { LLVMDisposeErrorMessage(message); }
                    }
                    if (requestedPasses is null && ReuseObjectStorage(context, module))
                    {
                        if (LLVMVerifyModule(module, 2, out error) != 0)
                            throw new InvalidOperationException($"LLVM storage reuse verification failed: {TakeMessage(error)}");
                        if (error != 0) LLVMDisposeMessage(error);
                        passError = LLVMRunPasses(module, "default<O2>", machine, options);
                        if (passError != 0)
                        {
                            var message = LLVMGetErrorMessage(passError);
                            try { throw new InvalidOperationException($"LLVM storage reuse cleanup failed: {Marshal.PtrToStringUTF8(message)}"); }
                            finally { LLVMDisposeErrorMessage(message); }
                        }
                    }
                    if (requestedPasses is null && OptimizeDynamicAppendLoops(context, module, machine, options))
                    {
                        if (LLVMVerifyModule(module, 2, out error) != 0)
                            throw new InvalidOperationException($"LLVM append optimization verification failed: {TakeMessage(error)}");
                        if (error != 0) LLVMDisposeMessage(error);
                    }
                    if (requestedPasses is null) InlineNullableDropChecks(context, module, machine, options);
                }
                finally { LLVMDisposePassBuilderOptions(options); }
            }
            // Separate surviving functions without changing their linkage, alignment or code.
            // NODUPLICATES avoids treating independently defined functions as ODR copies.
            using (timings?.Measure("llvm.function-sections"))
            {
                const int noDuplicatesSelection = 3;
                for (var function = LLVMGetFirstFunction(module); function != 0; function = LLVMGetNextFunction(function))
                {
                    if (LLVMCountBasicBlocks(function) == 0 || LLVMGetComdat(function) != 0) continue;
                    var name = LLVMGetValueName2(function, out var length);
                    var comdat = LLVMGetOrInsertComdat(module, Marshal.PtrToStringUTF8(name, checked((int)length))!);
                    LLVMSetComdatSelectionKind(comdat, noDuplicatesSelection);
                    LLVMSetComdat(function, comdat);
                }
            }
            using (timings?.Measure("llvm.data-sections"))
            {
                const int internalLinkage = 8, privateLinkage = 9, noDuplicatesSelection = 3;
                for (var global = LLVMGetFirstGlobal(module); global != 0; global = LLVMGetNextGlobal(global))
                {
                    var linkage = LLVMGetLinkage(global);
                    if (linkage is not (internalLinkage or privateLinkage) || LLVMGetInitializer(global) == 0 ||
                        LLVMGetComdat(global) != 0 || LLVMIsThreadLocal(global) != 0 ||
                        !string.IsNullOrEmpty(Marshal.PtrToStringUTF8(LLVMGetSection(global)))) continue;
                    var name = LLVMGetValueName2(global, out var length);
                    var key = Marshal.PtrToStringUTF8(name, checked((int)length))!;
                    if (key.StartsWith("llvm.", StringComparison.Ordinal)) continue;
                    // COFF needs a non-private key symbol; internal linkage keeps it module-local.
                    if (linkage == privateLinkage) LLVMSetLinkage(global, internalLinkage);
                    var comdat = LLVMGetOrInsertComdat(module, key);
                    LLVMSetComdatSelectionKind(comdat, noDuplicatesSelection);
                    LLVMSetComdat(global, comdat);
                }
            }
            // Snapshot the actual module after the pass pipeline, before instruction selection.
            byte[]? snapshot = null;
            if (codegenIrPath is not null || cache?.CanStore == true)
            {
                using var snapshotTiming = timings?.Measure("llvm.snapshot");
                var path = codegenIrPath ?? Path.Combine(Path.GetTempPath(), "sharpest-" + Guid.NewGuid().ToString("N") + ".ll");
                try
                {
                    if (LLVMPrintModuleToFile(module, Path.GetFullPath(path), out error) != 0)
                        throw new InvalidOperationException($"LLVM 代码生成前 IR 保存失败：{TakeMessage(error)}");
                    if (cache?.CanStore == true) snapshot = File.ReadAllBytes(path);
                }
                finally { if (codegenIrPath is null) File.Delete(path); }
            }
            using (timings?.Measure("llvm.object"))
                if (LLVMTargetMachineEmitToFile(machine, module, Path.GetFullPath(outputPath), 1, out error) != 0)
                    throw new InvalidOperationException($"LLVM 对象生成失败：{TakeMessage(error)}");
            if (snapshot is not null)
            {
                using var storeTiming = timings?.Measure("native.cache.store");
                cache!.Store(outputPath, snapshot);
            }
        }
        finally
        {
            if (machine != 0) LLVMDisposeTargetMachine(machine);
            if (module != 0) LLVMDisposeModule(module);
            LLVMContextDispose(context);
        }
    }

    private static void InlineNullableDropChecks(nint context, nint module, nint machine, nint options)
    {
        var release = LLVMGetNamedFunction(module, "sharpest_drop");
        var allocKind = LLVMGetEnumAttributeKindForName("allockind", 9);
        if (release == 0 || LLVMCountBasicBlocks(release) == 0 ||
            LLVMGetEnumAttributeAtIndex(release, uint.MaxValue, allocKind) == 0) return;
        var callers = new HashSet<nint>();
        for (var use = LLVMGetFirstUse(release); use != 0; use = LLVMGetNextUse(use))
        {
            var call = LLVMGetUser(use);
            if (LLVMIsACallInst(call) != 0 && LLVMGetCalledValue(call) == release)
                callers.Add(LLVMGetBasicBlockParent(LLVMGetInstructionParent(call)));
        }
        // Preserve matching allocator/free calls through allocation elimination and
        // storage reuse, then expose the null guard. The non-null release stays shared.
        var noInlineKind = LLVMGetEnumAttributeKindForName("noinline", 8);
        var alwaysInlineKind = LLVMGetEnumAttributeKindForName("alwaysinline", 12);
        LLVMRemoveEnumAttributeAtIndex(release, uint.MaxValue, noInlineKind);
        LLVMAddAttributeAtIndex(release, uint.MaxValue, LLVMCreateEnumAttribute(context, alwaysInlineKind, 0));
        var error = LLVMRunPasses(module, "always-inline", machine, options);
        if (error != 0)
        {
            var message = LLVMGetErrorMessage(error);
            try { throw new InvalidOperationException($"LLVM drop guard inlining failed: {Marshal.PtrToStringUTF8(message)}"); }
            finally { LLVMDisposeErrorMessage(message); }
        }
        // Only callers whose null checks were exposed need the late cleanup.
        // Allocation, element-drop and panic effects remain visible to LLVM.
        var loopCallers = callers.Where(HasInvariantPureCycle).ToHashSet();
        callers.ExceptWith(loopCallers);
        var loopsChanged = CleanupControlFlow(context, module, machine, options, loopCallers,
            LoopCleanupPasses, "drop loop cleanup");
        var guardsChanged = CleanupControlFlow(context, module, machine, options, callers,
            "function(instsimplify,correlated-propagation,simplifycfg)", "drop guard cleanup");
        if (!loopsChanged && !guardsChanged) return;
        if (LLVMVerifyModule(module, 2, out error) != 0)
            throw new InvalidOperationException($"LLVM drop cleanup verification failed: {TakeMessage(error)}");
        if (error != 0) LLVMDisposeMessage(error);
    }

    private static bool OptimizeDynamicAppendLoops(nint context, nint module, nint machine, nint options)
    {
        const string marker = "sharpest.dynamic.append";
        var kind = LLVMGetMDKindIDInContext(context, marker, (uint)marker.Length);
        var selected = new HashSet<nint>();
        for (var function = LLVMGetFirstFunction(module); function != 0; function = LLVMGetNextFunction(function))
        {
            if (LLVMCountBasicBlocks(function) == 0) continue;
            for (var block = LLVMGetFirstBasicBlock(function); block != 0 && !selected.Contains(function); block = LLVMGetNextBasicBlock(block))
                for (var instruction = LLVMGetFirstInstruction(block); instruction != 0; instruction = LLVMGetNextInstruction(instruction))
                    if (LLVMGetMetadata(instruction, kind) != 0) { selected.Add(function); break; }
        }
        return CleanupControlFlow(context, module, machine, options, selected, LoopCleanupPasses, "append optimization");
    }

    private static bool CleanupControlFlow(nint context, nint module, nint machine, nint options,
        HashSet<nint> selected, string passes, string operation)
    {
        if (selected.Count == 0) return false;
        const uint functionIndex = uint.MaxValue;
        var optNoneKind = LLVMGetEnumAttributeKindForName("optnone", 7);
        var noInlineKind = LLVMGetEnumAttributeKindForName("noinline", 8);
        var alwaysInlineKind = LLVMGetEnumAttributeKindForName("alwaysinline", 12);
        var optNone = LLVMCreateEnumAttribute(context, optNoneKind, 0);
        var noInline = LLVMCreateEnumAttribute(context, noInlineKind, 0);
        var protectedFunctions = new List<(nint Function, nint AlwaysInline, bool HadNoInline, bool HadOptNone)>();
        try
        {
            // The C pass runner accepts a module. Exclude unmarked definitions for
            // this pass only, then restore their attributes before code generation.
            for (var function = LLVMGetFirstFunction(module); function != 0; function = LLVMGetNextFunction(function))
            {
                if (LLVMCountBasicBlocks(function) == 0 || selected.Contains(function)) continue;
                var alwaysInline = LLVMGetEnumAttributeAtIndex(function, functionIndex, alwaysInlineKind);
                var hadNoInline = LLVMGetEnumAttributeAtIndex(function, functionIndex, noInlineKind) != 0;
                var hadOptNone = LLVMGetEnumAttributeAtIndex(function, functionIndex, optNoneKind) != 0;
                protectedFunctions.Add((function, alwaysInline, hadNoInline, hadOptNone));
                if (alwaysInline != 0) LLVMRemoveEnumAttributeAtIndex(function, functionIndex, alwaysInlineKind);
                if (!hadNoInline) LLVMAddAttributeAtIndex(function, functionIndex, noInline);
                if (!hadOptNone) LLVMAddAttributeAtIndex(function, functionIndex, optNone);
            }
            var error = LLVMRunPasses(module, passes, machine, options);
            if (error != 0)
            {
                var message = LLVMGetErrorMessage(error);
                try { throw new InvalidOperationException($"LLVM {operation} failed: {Marshal.PtrToStringUTF8(message)}"); }
                finally { LLVMDisposeErrorMessage(message); }
            }
        }
        finally
        {
            foreach (var (function, alwaysInline, hadNoInline, hadOptNone) in protectedFunctions)
            {
                if (!hadOptNone) LLVMRemoveEnumAttributeAtIndex(function, functionIndex, optNoneKind);
                if (!hadNoInline) LLVMRemoveEnumAttributeAtIndex(function, functionIndex, noInlineKind);
                if (alwaysInline != 0) LLVMAddAttributeAtIndex(function, functionIndex, alwaysInline);
            }
        }
        return true;
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetBasicBlockParent(nint block);

    private static void ValidateLayouts(nint context, nint layout, IReadOnlyList<TypeSymbol> types)
    {
        var array = LLVMGetTypeByName2(context, "sharpest.array");
        if (array != 0 && (LLVMABISizeOfType(layout, array) != 16 || LLVMABIAlignmentOfType(layout, array) != 8 ||
            LLVMCountStructElementTypes(array) != 2 || LLVMOffsetOfElement(layout, array, 0) != 0 || LLVMOffsetOfElement(layout, array, 1) != 8))
            throw new InvalidOperationException("LLVM 与 Sharpest 的数组句柄布局不一致。");
        var list = LLVMGetTypeByName2(context, "sharpest.list");
        var text = LLVMGetTypeByName2(context, "sharpest.string");
        if (types.Contains(TypeSymbol.String) && text == 0 || text != 0 && (LLVMABISizeOfType(layout, text) != 16 || LLVMABIAlignmentOfType(layout, text) != 8 ||
            LLVMCountStructElementTypes(text) != 3 || LLVMOffsetOfElement(layout, text, 0) != 0 ||
            LLVMOffsetOfElement(layout, text, 1) != 8 || LLVMOffsetOfElement(layout, text, 2) != 12))
            throw new InvalidOperationException("LLVM 与 Sharpest 的 UTF-8 string 句柄布局不一致。");
        if (list != 0 && (LLVMABISizeOfType(layout, list) != 16 || LLVMABIAlignmentOfType(layout, list) != 8 ||
            LLVMCountStructElementTypes(list) != 3 || LLVMOffsetOfElement(layout, list, 0) != 0 ||
            LLVMOffsetOfElement(layout, list, 1) != 8 || LLVMOffsetOfElement(layout, list, 2) != 12))
            throw new InvalidOperationException("LLVM 与 Sharpest 的 List 句柄布局不一致。");
        var iterator = LLVMGetTypeByName2(context, "sharpest.iterator");
        if (iterator != 0 && (LLVMABISizeOfType(layout, iterator) != 16 || LLVMABIAlignmentOfType(layout, iterator) != 8 ||
            LLVMCountStructElementTypes(iterator) != 3 || LLVMOffsetOfElement(layout, iterator, 0) != 0 ||
            LLVMOffsetOfElement(layout, iterator, 1) != 8 || LLVMOffsetOfElement(layout, iterator, 2) != 12))
            throw new InvalidOperationException("LLVM 与 Sharpest 的拥有迭代器布局不一致。");
        foreach (var variant in types.OfType<VariantTypeSymbol>())
        {
            var actual = LLVMGetTypeByName2(context, $"sharpest.variant{variant.Id}");
            var expected = TargetLayout.Get(variant);
            var encoding = TargetLayout.GetVariant(variant);
            if (actual == 0 || LLVMABISizeOfType(layout, actual) != (ulong)expected.Size ||
                LLVMABIAlignmentOfType(layout, actual) != (uint)expected.Alignment ||
                LLVMCountStructElementTypes(actual) != (encoding.PayloadSize == 0 ? 2u : variant.UsesNullNiche ? 1u : encoding.Niche is null ? 3u : 2u) ||
                LLVMOffsetOfElement(layout, actual, encoding.Niche is null ? 1u : 0u) != (ulong)encoding.PayloadOffset ||
                encoding.Niche is not null && !variant.UsesNullNiche &&
                    LLVMOffsetOfElement(layout, actual, 1) != (ulong)encoding.Alignment)
                throw new InvalidOperationException($"LLVM 与 Sharpest 的 {variant} 分支布局不一致。");
        }
        foreach (var type in types.OfType<NamedTypeSymbol>().Where(t => !t.IsStatic))
        {
            var actual = LLVMGetTypeByName2(context, $"t{type.Id}");
            if (actual == 0) throw new InvalidOperationException($"LLVM 缺少类型 {type} 的布局。");
            var expected = type.IsStruct ? TargetLayout.Get(type) : TargetLayout.GetObjectPayload(type);
            if (LLVMABISizeOfType(layout, actual) != (ulong)expected.Size ||
                LLVMABIAlignmentOfType(layout, actual) != (uint)expected.Alignment ||
                LLVMCountStructElementTypes(actual) != (uint)(expected.Fields.Count +
                    (!type.IsStruct && type.Fields.All(f => TargetLayout.Get(f.Type).Size == 0) ? 1 : 0)))
                throw new InvalidOperationException($"LLVM 与 Sharpest 的 {type} 大小、对齐或字段数不一致。");
            foreach (var field in expected.Fields)
                if (LLVMOffsetOfElement(layout, actual, (uint)field.Field.Index) != (ulong)field.Offset)
                    throw new InvalidOperationException($"LLVM 与 Sharpest 的 {type}.{field.Field.Name} 字段偏移不一致。");
        }
    }

    private static bool Initialize()
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("当前原生后端仅支持 Windows x64 宿主与目标。");
        LLVMGetVersion(out var major, out var minor, out var patch);
        if (major != 20 || minor != 1 || patch != 2)
            throw new InvalidOperationException($"需要固定的 LLVM 20.1.2，实际为 {major}.{minor}.{patch}。");
        // Keep conditional branches and fused compare/branch pairs inside 32-byte
        // boundaries. Configure LLVM once, before any target machine is created.
        LLVMParseCommandLineOptions(2, ["sharpest", "-x86-branches-within-32B-boundaries"], "");
        LLVMInitializeX86TargetInfo();
        LLVMInitializeX86Target();
        LLVMInitializeX86TargetMC();
        LLVMInitializeX86AsmPrinter();
        return true;
    }

    private static string TakeMessage(nint message)
    {
        try { return Marshal.PtrToStringUTF8(message) ?? "未知 LLVM 错误"; }
        finally { if (message != 0) LLVMDisposeMessage(message); }
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMGetVersion(out uint major, out uint minor, out uint patch);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMParseCommandLineOptions(int count,
        [In, MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPStr, SizeParamIndex = 0)] string[] arguments, string overview);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMInitializeX86TargetInfo();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMInitializeX86Target();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMInitializeX86TargetMC();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMInitializeX86AsmPrinter();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMContextCreate();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMContextDispose(nint context);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMCreateMemoryBufferWithMemoryRangeCopy(byte[] data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMParseIRInContext(nint context, nint buffer, out nint module, out nint error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMVerifyModule(nint module, int action, out nint error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeModule(nint module);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMPrintModuleToFile(nint module, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, out nint error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeMessage(nint message);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMGetTargetFromTriple([MarshalAs(UnmanagedType.LPUTF8Str)] string triple, out nint target, out nint error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMCreateTargetMachine(nint target, [MarshalAs(UnmanagedType.LPUTF8Str)] string triple, [MarshalAs(UnmanagedType.LPUTF8Str)] string cpu, [MarshalAs(UnmanagedType.LPUTF8Str)] string features, int level, int relocation, int codeModel);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeTargetMachine(nint machine);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMCreateTargetDataLayout(nint machine);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMSetModuleDataLayout(nint module, nint layout);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeTargetData(nint layout);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetTypeByName2(nint context, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern ulong LLVMABISizeOfType(nint layout, nint type);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMABIAlignmentOfType(nint layout, nint type);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMCountStructElementTypes(nint type);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern ulong LLVMOffsetOfElement(nint layout, nint type, uint element);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMTargetMachineEmitToFile(nint machine, nint module, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int type, out nint error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMCreatePassBuilderOptions();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposePassBuilderOptions(nint options);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMGetMDKindIDInContext(nint context, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, uint length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetFirstFunction(nint module);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetFirstGlobal(nint module);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetNextGlobal(nint global);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetInitializer(nint global);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMGetLinkage(nint global);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMSetLinkage(nint global, int linkage);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetSection(nint global);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern int LLVMIsThreadLocal(nint global);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetNextFunction(nint function);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetValueName2(nint value, out nuint length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetComdat(nint value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetOrInsertComdat(nint module, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMSetComdatSelectionKind(nint comdat, int kind);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMSetComdat(nint value, nint comdat);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMCountBasicBlocks(nint function);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetFirstBasicBlock(nint function);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetNextBasicBlock(nint block);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetFirstInstruction(nint block);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetNextInstruction(nint instruction);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetMetadata(nint instruction, uint kind);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern uint LLVMGetEnumAttributeKindForName([MarshalAs(UnmanagedType.LPUTF8Str)] string name, nuint length);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMCreateEnumAttribute(nint context, uint kind, ulong value);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetEnumAttributeAtIndex(nint function, uint index, uint kind);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMAddAttributeAtIndex(nint function, uint index, nint attribute);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMRemoveEnumAttributeAtIndex(nint function, uint index, uint kind);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMRunPasses(nint module, [MarshalAs(UnmanagedType.LPUTF8Str)] string passes, nint machine, nint options);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern nint LLVMGetErrorMessage(nint error);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern void LLVMDisposeErrorMessage(nint error);
}
