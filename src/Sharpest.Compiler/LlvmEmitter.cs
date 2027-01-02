using System.Globalization;
using System.Text;

namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private readonly StringBuilder text = new();
    private int register;
    private int guard;
    private readonly Dictionary<SequenceTypeSymbol, int> ownedArrays = [];
    private readonly Dictionary<ListTypeSymbol, int> lists = [];
    private readonly Dictionary<ListTypeSymbol, int> arrayConversions = [];
    private readonly Dictionary<IteratorTypeSymbol, int> iterators = [];
    private HashSet<int> payloadParameters = [];
    private IReadOnlySet<LirBinary> unsignedRemainders = new HashSet<LirBinary>();
    private DropStateAnalysis dropStates = DropStateAnalysis.Empty;

    public static string Emit(LirProgram program)
    {
        var entry = program.EntryPoint ?? throw new InvalidOperationException("库编译没有可执行 Main。");
        var emitter = EmitModule(program);
        emitter.EmitEntry(entry);
        return emitter.text.ToString();
    }

    public static string EmitLibrary(LirProgram program, IReadOnlyList<NativeExport> exports)
    {
        var functions = NativeExport.Resolve(program, exports);
        var emitter = EmitModule(program);
        for (var i = 0; i < exports.Count; i++)
        {
            var function = functions[i];
            var type = Type(function.ReturnType);
            var indirectResult = NativeAbi.IsIndirectValue(function.ReturnType);
            var nativeResult = indirectResult ? "void" : NativeValueType(function.ReturnType);
            var parameters = function.Parameters.SelectMany((p, index) => p.Type is SpanTypeSymbol
                ? new[] { $"ptr %a{index}_data", $"i32 %a{index}_length" }
                : new[] { $"{(p.Mode != ParameterMode.Value ? "ptr" : NativeValueType(p.Type))} %a{index}" }).ToList();
            if (indirectResult) parameters.Insert(0, $"ptr sret({type}) align {TargetLayout.Get(function.ReturnType).Alignment} %return");
            var args = string.Join(", ", parameters);
            var calls = string.Join(", ", function.Parameters.Select((p, index) => p.Type is SpanTypeSymbol
                ? $"%sharpest.array %a{index}_view" : p.Mode == ParameterMode.Out ? $"ptr %a{index}_output" : p.Mode != ParameterMode.Value ? $"ptr %a{index}" : NativeAbi.IsStruct(p.Type) ? $"{Type(p.Type)} %a{index}_value" : $"{Type(p.Type)} %a{index}"));
            emitter.Line($"define {nativeResult} @sharpest_export_{exports[i].Name}({args}) {{");
            if (NativeAbi.IsStruct(function.ReturnType) && !indirectResult)
                emitter.Line($"  %return_bits = alloca {type}, align 16");
            for (var index = 0; index < function.Parameters.Count; index++)
            {
                // Entry-block allocas are fixed stack slots, including in unoptimized builds.
                var parameter = function.Parameters[index];
                if (parameter.Mode == ParameterMode.Out)
                    emitter.Line($"  %a{index}_output = alloca {Type(parameter.Type)}, align {TargetLayout.Get(parameter.Type).Alignment}");
                else if (parameter.Mode == ParameterMode.Value && NativeAbi.IsStruct(parameter.Type) && !NativeAbi.IsIndirectValue(parameter.Type))
                    emitter.Line($"  %a{index}_copy = alloca {Type(parameter.Type)}, align 16");
            }
            string? invalid = null;
            for (var index = 0; index < function.Parameters.Count; index++)
            {
                var parameter = function.Parameters[index];
                if (parameter.Mode != ParameterMode.Value)
                {
                    emitter.Line($"  %a{index}_address = ptrtoint ptr %a{index} to i64");
                    emitter.Line($"  %a{index}_lowbits = and i64 %a{index}_address, {TargetLayout.Get(parameter.Type).Alignment - 1}");
                    emitter.Line($"  %a{index}_unaligned = icmp ne i64 %a{index}_lowbits, 0");
                    emitter.Line($"  %a{index}_null = icmp eq ptr %a{index}, null");
                    emitter.Line($"  %a{index}_invalid = or i1 %a{index}_unaligned, %a{index}_null");
                }
                else if (parameter.Type is SpanTypeSymbol span)
                {
                    // Shape checks do not prove that a foreign region is accessible.
                    emitter.Line($"  %a{index}_negative = icmp slt i32 %a{index}_length, 0");
                    emitter.Line($"  %a{index}_null = icmp eq ptr %a{index}_data, null");
                    emitter.Line($"  %a{index}_nonempty = icmp ne i32 %a{index}_length, 0");
                    emitter.Line($"  %a{index}_badnull = and i1 %a{index}_null, %a{index}_nonempty");
                    emitter.Line($"  %a{index}_invalid = or i1 %a{index}_negative, %a{index}_badnull");
                    if (TargetLayout.Get(span.ElementType).Alignment > 1)
                    {
                        emitter.Line($"  %a{index}_address = ptrtoint ptr %a{index}_data to i64");
                        emitter.Line($"  %a{index}_lowbit = and i64 %a{index}_address, {TargetLayout.Get(span.ElementType).Alignment - 1}");
                        emitter.Line($"  %a{index}_unaligned = icmp ne i64 %a{index}_lowbit, 0");
                        emitter.Line($"  %a{index}_shapeinvalid = or i1 %a{index}_invalid, %a{index}_unaligned");
                    }
                }
                else continue;
                var shape = parameter.Type is SpanTypeSymbol { ElementType: var element } && TargetLayout.Get(element).Alignment > 1
                    ? $"%a{index}_shapeinvalid" : $"%a{index}_invalid";
                if (invalid is not null)
                    emitter.Line($"  %a{index}_anyinvalid = or i1 {invalid}, {shape}");
                invalid = invalid is null ? shape : $"%a{index}_anyinvalid";
            }
            if (function.Parameters.Any(p => p.Mode is ParameterMode.In or ParameterMode.Ref ||
                p.Type is SpanTypeSymbol span && (!span.ReadOnly || span.ElementType != TypeSymbol.Byte && span.ElementType != TypeSymbol.Char)))
                emitter.EmitWritableExportChecks(function, ref invalid);
            if (invalid is not null)
            {
                emitter.Line($"  br i1 {invalid}, label %invalid, label %valid");
                emitter.Line("invalid:");
                emitter.Line("  call void @ExitProcess(i32 70)");
                emitter.Line("  unreachable");
                emitter.Line("valid:");
                for (var index = 0; index < function.Parameters.Count; index++)
                {
                    if (function.Parameters[index].Type is not SpanTypeSymbol) continue;
                    emitter.Line($"  %a{index}_pointer = insertvalue %sharpest.array poison, ptr %a{index}_data, 0");
                    emitter.Line($"  %a{index}_view = insertvalue %sharpest.array %a{index}_pointer, i32 %a{index}_length, 1");
                }
            }
            for (var index = 0; index < function.Parameters.Count; index++)
            {
                var parameter = function.Parameters[index];
                if (parameter.Mode != ParameterMode.Value || !NativeAbi.IsStruct(parameter.Type)) continue;
                var address = $"%a{index}";
                if (!NativeAbi.IsIndirectValue(parameter.Type))
                {
                    address += "_copy";
                    emitter.Line($"  store {NativeValueType(parameter.Type)} %a{index}, ptr {address}, align 16");
                }
                emitter.Line($"  %a{index}_value = load {Type(parameter.Type)}, ptr {address}, align 16");
            }
            emitter.Line($"  {(function.ReturnType == TypeSymbol.Void ? "" : "%result = ")}call {type} @s{function.Id}({calls})");
            for (var index = 0; index < function.Parameters.Count; index++)
            {
                if (function.Parameters[index].Mode != ParameterMode.Out) continue;
                emitter.Line($"  %a{index}_value = load {Type(function.Parameters[index].Type)}, ptr %a{index}_output, align {TargetLayout.Get(function.Parameters[index].Type).Alignment}");
                emitter.Line($"  store {Type(function.Parameters[index].Type)} %a{index}_value, ptr %a{index}, align {TargetLayout.Get(function.Parameters[index].Type).Alignment}");
            }
            if (NativeAbi.IsStruct(function.ReturnType))
            {
                if (indirectResult)
                {
                    emitter.Line($"  store {type} %result, ptr %return, align {TargetLayout.Get(function.ReturnType).Alignment}");
                    emitter.Line("  ret void");
                }
                else
                {
                    emitter.Line($"  store {nativeResult} 0, ptr %return_bits, align 16");
                    emitter.Line($"  store {type} %result, ptr %return_bits, align 16");
                    emitter.Line($"  %bits = load {nativeResult}, ptr %return_bits, align 16");
                    emitter.Line($"  ret {nativeResult} %bits");
                }
            }
            else emitter.Line(function.ReturnType == TypeSymbol.Void ? "  ret void" : $"  ret {type} %result");
            emitter.Line("}");
        }
        return emitter.text.ToString();
    }

    private void EmitWritableExportChecks(FunctionSymbol function, ref string? invalid)
    {
        var regions = function.Parameters.Select((p, index) => (Parameter: p, Index: index))
            .Where(p => p.Parameter.Type is SpanTypeSymbol || p.Parameter.Mode is ParameterMode.In or ParameterMode.Ref).ToArray();
        foreach (var (parameter, index) in regions)
        {
            // Integer ranges avoid dereferencing foreign memory or assuming inbounds pointers.
            if (parameter.Type is SpanTypeSymbol span)
            {
                Line($"  %a{index}_range_start = ptrtoint ptr %a{index}_data to i64");
                Line($"  %a{index}_range_length = zext i32 %a{index}_length to i64");
                Line($"  %a{index}_range_bytes = mul i64 %a{index}_range_length, {TargetLayout.Get(span.ElementType).Size}");
            }
            else
            {
                Line($"  %a{index}_range_start = ptrtoint ptr %a{index} to i64");
                Line($"  %a{index}_range_bytes = add i64 0, {TargetLayout.Get(parameter.Type).Size}");
            }
            Line($"  %a{index}_range_end = add i64 %a{index}_range_start, %a{index}_range_bytes");
            Line($"  %a{index}_range_wraps = icmp ult i64 %a{index}_range_end, %a{index}_range_start");
            Line($"  %a{index}_range_invalid = or i1 {invalid}, %a{index}_range_wraps");
            invalid = $"%a{index}_range_invalid";
        }
        for (var left = 0; left < regions.Length; left++)
        for (var right = left + 1; right < regions.Length; right++)
        {
            var a = regions[left];
            var b = regions[right];
            if (ReadOnly(a.Parameter) && ReadOnly(b.Parameter)) continue;
            var name = $"%a{a.Index}_a{b.Index}";
            Line($"  {name}_left = icmp ult i64 %a{a.Index}_range_start, %a{b.Index}_range_end");
            Line($"  {name}_right = icmp ult i64 %a{b.Index}_range_start, %a{a.Index}_range_end");
            Line($"  {name}_intersects = and i1 {name}_left, {name}_right");
            var nonemptyA = a.Parameter.Type is SpanTypeSymbol ? $"%a{a.Index}_nonempty" : "true";
            var nonemptyB = b.Parameter.Type is SpanTypeSymbol ? $"%a{b.Index}_nonempty" : "true";
            Line($"  {name}_nonempty = and i1 {nonemptyA}, {nonemptyB}");
            Line($"  {name}_overlap = and i1 {name}_intersects, {name}_nonempty");
            Line($"  {name}_invalid = or i1 {invalid}, {name}_overlap");
            invalid = $"{name}_invalid";
        }
        // Numeric out parameters use private slots during the call, so external copyback may still alias.

        static bool ReadOnly(VariableSymbol parameter) => parameter.Mode == ParameterMode.In ||
            parameter.Type is SpanTypeSymbol { ReadOnly: true };
    }

    private static LlvmEmitter EmitModule(LirProgram program)
    {
        var emitter = new LlvmEmitter();
        var valueTypes = program.LayoutTypes;
        foreach (var array in valueTypes.OfType<SequenceTypeSymbol>()
            .Where(a => a is ArrayTypeSymbol or ListTypeSymbol && !a.ElementType.IsCopy).Distinct())
            emitter.ownedArrays.Add(array, emitter.ownedArrays.Count);
        foreach (var list in valueTypes.OfType<ListTypeSymbol>())
            emitter.lists.Add(list, emitter.lists.Count);
        foreach (var list in program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirIntoArray>().Select(c => (ListTypeSymbol)c.Source.Type).Distinct())
            emitter.arrayConversions.Add(list, emitter.arrayConversions.Count);
        foreach (var iterator in valueTypes.OfType<IteratorTypeSymbol>())
            emitter.iterators.Add(iterator, emitter.iterators.Count);
        emitter.Line("; Sharpest prototype - generated from checked LIR");
        emitter.Line("target triple = \"x86_64-pc-windows-msvc\"");
        foreach (var function in NativeImport.Functions(program).DistinctBy(function => function.NativeImport!.EntryPoint))
        {
            emitter.Line($"; native import {function.NativeImport!.Library}!{function.NativeImport.EntryPoint}");
            emitter.Line($"@__imp_{function.NativeImport.EntryPoint} = external global ptr");
        }
        emitter.Line("declare dllimport void @ExitProcess(i32) noreturn");
        emitter.Line("declare void @llvm.lifetime.start.p0(i64 immarg, ptr nocapture)");
        emitter.Line("declare void @llvm.lifetime.end.p0(i64 immarg, ptr nocapture)");
        emitter.Line("declare void @llvm.memcpy.p0.p0.i64(ptr noalias nocapture writeonly, ptr noalias nocapture readonly, i64, i1 immarg)");
        if (program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).Any(i => i is LirSpanCopy or LirListRemoveAt or LirListRemoveRange or LirListInsert or LirListInsertRange))
            emitter.Line("declare void @llvm.memmove.p0.p0.i64(ptr nocapture writeonly, ptr nocapture readonly, i64, i1 immarg)");
        if (program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).Any(i => i is LirSequenceEqual equal && !NumericTypes.IsFloating(((SpanTypeSymbol)equal.Left.Type).ElementType)))
            emitter.Line("declare i32 @memcmp(ptr nocapture readonly, ptr nocapture readonly, i64) nounwind willreturn memory(argmem: read)");
        emitter.EmitCheckedDeclarations(program);
        emitter.EmitFloatingDeclarations(program);
        emitter.EmitBitOperationDeclarations(program);
        emitter.Line("%sharpest.array = type { ptr, i32 }");
        emitter.Line("%sharpest.list = type { ptr, i32, i32 }");
        emitter.Line("%sharpest.iterator = type { ptr, i32, i32 }");
        emitter.EmitStaticViewData(program);
        if (valueTypes.Contains(TypeSymbol.String)) emitter.EmitStringData(program);
        foreach (var type in program.Types)
        {
            var fields = string.Join(", ", type.Fields.Select(f => Type(f.Type)));
            // Classes retain distinct allocated objects even when every field is zero-sized.
            if (!type.IsStruct && type.Fields.All(f => TargetLayout.Get(f.Type).Size == 0))
                fields += fields.Length == 0 ? "i8" : ", i8";
            emitter.Line($"%t{type.Id} = type {{ {fields} }}");
        }
        foreach (var variant in valueTypes.OfType<VariantTypeSymbol>())
        {
            var layout = TargetLayout.GetVariant(variant);
            // Use a full-width scalar carrier: typed bool/struct carriers could truncate
            // another arm's bits when the whole union is transported by value.
            var carrier = layout.Alignment == 8 ? "ptr" : $"i{layout.Alignment * 8}";
            var fields = layout.PayloadSize == 0 ? "i8, [0 x i8]" : variant.UsesNullNiche ? "ptr" : layout.Niche is not null
                ? $"{carrier}, [{layout.TailBytes} x i8]" : $"i8, {carrier}, [{layout.TailBytes} x i8]";
            emitter.Line($"%sharpest.variant{variant.Id} = type {{ {fields} }}");
        }
        if (valueTypes.OfType<SequenceTypeSymbol>().Any(t => TargetLayout.Get(t.ElementType).Size == 0))
            emitter.Line("@sharpest_zst = private global i8 0, align 1");
        var appendsStrings = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).Any(i => i is LirStringAppend or LirConsoleReadLine);
        if (appendsStrings || emitter.lists.Count != 0 || program.Functions.Any(f => f.Slots.Any(s => s.OwnsValue)))
        {
            emitter.EmitHeapRuntime();
            if (valueTypes.Contains(TypeSymbol.String)) emitter.EmitStringDropHelper();
            emitter.EmitListAddHelpers(program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).Any(i => i is LirStringConcat or LirStringInterpolation), appendsStrings,
                program.EntryPoint?.Parameters.Count == 1 || program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).Any(i => i is LirSpanToArray or LirNewArray { InitializationOverwritten: true }));
            if (appendsStrings) emitter.EmitStringAppendHelper();
            emitter.EmitListEnsureCapacityHelpers(program);
            emitter.EmitListSetCapacityHelpers(program);
            emitter.EmitListTrimExcessHelpers(program);
            emitter.EmitListClearHelpers(program);
            emitter.EmitListRemoveAtHelpers(program);
            emitter.EmitListRemoveRangeHelpers(program);
            emitter.EmitListInsertHelpers(program);
            emitter.EmitIntoArrayHelpers();
            emitter.EmitOwnedArrayDropHelpers();
            emitter.EmitIteratorDropHelpers();
            emitter.EmitVariantDropHelpers(valueTypes.OfType<VariantTypeSymbol>().Where(v => !v.IsCopy));
            emitter.EmitOwnedDropHelpers(program.Types.Where(t => !t.IsStatic && !t.IsCopy).ToArray());
        }
        foreach (var import in NativeImport.Functions(program).Where(NativeAbi.HasValueStructs))
            emitter.EmitNativeValueImport(import);
        emitter.EmitEquatableHelpers(program);
        emitter.EmitIndexOfAnyHelpers(program);
        emitter.EmitBinarySearchHelpers(program);
        emitter.EmitSortHelpers(program);
        emitter.EmitFloatingSequenceEqualHelpers(program);
        emitter.EmitInterpolationRuntime(program);
        var consoleInstructions = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        var writesConsole = consoleInstructions.Any(i => i is LirConsoleWrite);
        var readsConsole = consoleInstructions.Any(i => i is LirConsoleReadLine);
        if (writesConsole || readsConsole)
        {
            emitter.Line("declare dllimport ptr @GetStdHandle(i32)");
            emitter.Line("declare dllimport i32 @GetConsoleMode(ptr, ptr)");
            emitter.Line("declare dllimport i32 @MultiByteToWideChar(i32, i32, ptr, i32, ptr, i32)");
        }
        if (writesConsole) emitter.EmitConsoleRuntime();
        if (readsConsole) emitter.EmitConsoleInputRuntime(program.EntryPoint?.Parameters.Count == 1);
        foreach (var function in program.Functions) emitter.EmitFunction(function);
        return emitter;
    }

    private void EmitHeapRuntime()
    {
        Line("declare dllimport ptr @GetProcessHeap()");
        Line("declare dllimport noalias ptr @HeapAlloc(ptr, i32, i64)");
        Line("declare dllimport i32 @HeapFree(ptr, i32, ptr)");
        // Preserve the matching allocator calls until LLVM can reason about their lifetimes.
        // Allocation failure is observable only when an allocation actually remains necessary.
        Line("define internal noalias ptr @sharpest_alloc(i64 %size) noinline allocsize(0) allockind(\"alloc,zeroed\") \"alloc-family\"=\"sharpest_alloc\" {");
        Line("  %heap = call ptr @GetProcessHeap()");
        Line("  %object = call ptr @HeapAlloc(ptr %heap, i32 8, i64 %size)");
        Line("  %failed = icmp eq ptr %object, null");
        Line("  br i1 %failed, label %panic, label %ok");
        Line("panic:");
        Line("  call void @ExitProcess(i32 70)");
        Line("  unreachable");
        Line("ok:");
        Line("  ret ptr %object");
        Line("}");
        Line("define internal void @sharpest_drop(ptr allocptr %object) noinline allockind(\"free\") \"alloc-family\"=\"sharpest_alloc\" {");
        Line("  %empty = icmp eq ptr %object, null");
        Line("  br i1 %empty, label %done, label %release");
        Line("release:");
        Line("  call void @sharpest_dealloc(ptr nonnull %object)");
        Line("  br label %done");
        Line("done:");
        Line("  ret void");
        Line("}");
        Line("define internal void @sharpest_dealloc(ptr nonnull %object) noinline {");
        Line("  %heap = call ptr @GetProcessHeap()");
        Line("  %freed = call i32 @HeapFree(ptr %heap, i32 0, ptr %object)");
        Line("  ret void");
        Line("}");
    }

    private void EmitOwnedDropHelpers(IReadOnlyList<NamedTypeSymbol> types)
    {
        foreach (var type in types)
        {
            Line($"define internal void @sharpest_drop_type{type.Id}(ptr %object) {{");
            Line("entry:");
            if (type.Disposer is { } hook && !hook.PassesObjectPayload(0)) Line("  %receiver = alloca ptr, align 8");
            if (!type.IsStruct)
            {
                Line("  %empty = icmp eq ptr %object, null");
                Line("  br i1 %empty, label %done, label %release");
                Line("release:");
            }
            if (type.Disposer is { } disposer)
            {
                if (disposer.PassesObjectPayload(0)) Line($"  call void @s{disposer.Id}(ptr %object)");
                else
                {
                    Line("  store ptr %object, ptr %receiver");
                    Line($"  call void @s{disposer.Id}(ptr %receiver)");
                }
            }
            foreach (var field in type.Fields.Where(f => !f.Type.IsCopy))
            {
                if (field.Type is SequenceTypeSymbol sequence && TargetLayout.Get(sequence.ElementType).Size == 0) continue;
                Line($"  %field{field.Index} = getelementptr %t{type.Id}, ptr %object, i32 0, i32 {field.Index}");
                if (field.Type == TypeSymbol.String)
                {
                    Line($"  call void @sharpest_drop_string(ptr %field{field.Index})");
                    continue;
                }
                if (field.Type is IteratorTypeSymbol iterator)
                {
                    Line($"  %child{field.Index} = load %sharpest.iterator, ptr %field{field.Index}");
                    Line($"  call void @sharpest_drop_iterator{iterators[iterator]}(%sharpest.iterator %child{field.Index})");
                    continue;
                }
                if (field.Type is SequenceTypeSymbol array && !array.ElementType.IsCopy)
                {
                    Line($"  %child{field.Index} = load %sharpest.array, ptr %field{field.Index}");
                    Line($"  call void @sharpest_drop_array{ownedArrays[array]}(%sharpest.array %child{field.Index})");
                    continue;
                }
                if (field.Type is ArrayTypeSymbol or ListTypeSymbol)
                {
                    Line($"  %child{field.Index} = load ptr, ptr %field{field.Index}");
                    Line($"  call void @sharpest_drop(ptr %child{field.Index})");
                    continue;
                }
                if (field.Type is VariantTypeSymbol variant)
                {
                    Line($"  call void @sharpest_drop_variant{variant.Id}(ptr %field{field.Index})");
                    continue;
                }
                var childType = (NamedTypeSymbol)field.Type;
                if (childType.IsStruct)
                    Line($"  call void @sharpest_drop_type{childType.Id}(ptr %field{field.Index})");
                else
                {
                    Line($"  %child{field.Index} = load ptr, ptr %field{field.Index}");
                    // Owning fields may have been moved out on the executed path.
                    Line($"  call void @sharpest_drop_type{childType.Id}(ptr %child{field.Index})");
                }
            }
            if (!type.IsStruct)
            {
                Line("  call void @sharpest_drop(ptr %object)");
                Line("  br label %done");
                Line("done:");
            }
            Line("  ret void");
            Line("}");
        }
    }

    private void EmitOwnedArrayDropHelpers()
    {
        foreach (var (array, id) in ownedArrays)
        {
            var elementType = array.ElementType;
            Line($"define internal void @sharpest_drop_array{id}(%sharpest.array %array) {{");
            Line("entry:");
            Line("  %data = extractvalue %sharpest.array %array, 0");
            Line("  %length = extractvalue %sharpest.array %array, 1");
            Line("  %empty = icmp eq ptr %data, null");
            Line("  br i1 %empty, label %done, label %check");
            Line("check:");
            Line("  %index = phi i32 [ 0, %entry ], [ %next, %element ]");
            Line("  %more = icmp ult i32 %index, %length");
            Line("  br i1 %more, label %element, label %release");
            Line("element:");
            Line("  %offset = zext i32 %index to i64");
            Line($"  %slot = getelementptr {Type(elementType)}, ptr %data, i64 %offset");
            if (elementType == TypeSymbol.String)
                Line("  call void @sharpest_drop_string(ptr %slot)");
            else if (elementType is VariantTypeSymbol variant)
                Line($"  call void @sharpest_drop_variant{variant.Id}(ptr %slot)");
            else if (elementType is ArrayTypeSymbol)
                DropAt(elementType, "%slot");
            else
            {
                var named = (NamedTypeSymbol)elementType;
                if (!named.IsStruct) Line("  %value = load ptr, ptr %slot");
                Line($"  call void @sharpest_drop_type{named.Id}(ptr {(named.IsStruct ? "%slot" : "%value")})");
            }
            Line("  %next = add nuw i32 %index, 1");
            Line("  br label %check");
            Line("release:");
            Line("  call void @sharpest_drop(ptr %data)");
            Line("  br label %done");
            Line("done:");
            Line("  ret void");
            Line("}");
        }
    }

    private void EmitListAddHelpers(bool concatenatesStrings, bool appendsStrings, bool uninitializedArrays)
    {
        if (lists.Count != 0 || concatenatesStrings || appendsStrings || uninitializedArrays)
        {
            // Callers initialize every observable byte before publishing a list, string or array.
            Line("define internal noalias ptr @sharpest_alloc_uninit(i64 %size) noinline allocsize(0) allockind(\"alloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\" {");
            Line("  %heap = call ptr @GetProcessHeap()");
            Line("  %object = call ptr @HeapAlloc(ptr %heap, i32 0, i64 %size)");
            Line("  %failed = icmp eq ptr %object, null");
            Line("  br i1 %failed, label %panic, label %ok");
            Line("panic:");
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
            Line("ok:");
            Line("  ret ptr %object");
            Line("}");
        }
        if (lists.Count != 0 || appendsStrings)
        {
            Line("declare dllimport ptr @HeapReAlloc(ptr, i32, ptr, i64)");
            // Callers provide non-null storage and a positive size. Failure terminates;
            // the old allocation stays valid until the allocator reports success.
            Line("define internal ptr @sharpest_realloc(ptr allocptr %object, i64 %size) noinline allocsize(1) allockind(\"realloc,uninitialized\") \"alloc-family\"=\"sharpest_alloc\" {");
            Line("  %heap = call ptr @GetProcessHeap()");
            Line("  %resized = call ptr @HeapReAlloc(ptr %heap, i32 0, ptr %object, i64 %size)");
            Line("  %failed = icmp eq ptr %resized, null");
            Line("  br i1 %failed, label %panic, label %ok");
            Line("panic:");
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
            Line("ok:");
            Line("  ret ptr %resized");
            Line("}");
        }
        foreach (var (list, id) in lists)
        {
            var element = Type(list.ElementType);
            var size = TargetLayout.Get(list.ElementType).Size;
            // Count is the initialized prefix; spare capacity is never loaded as an element.
            Line($"define internal void @sharpest_list_add{id}(ptr noalias nocapture %list, {element} %value) {{");
            Line("entry:");
            Line("  %old = load %sharpest.list, ptr %list");
            Line("  %data = extractvalue %sharpest.list %old, 0");
            Line("  %count = extractvalue %sharpest.list %old, 1");
            Line("  %capacity = extractvalue %sharpest.list %old, 2");
            Line("  %full = icmp eq i32 %count, %capacity");
            Line("  br i1 %full, label %grow, label %append");
            Line("grow:");
            Line("  %limit = icmp eq i32 %count, 2147483647");
            Line("  br i1 %limit, label %panic, label %resize");
            Line("panic:");
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
            Line("resize:");
            Line("  %zero = icmp eq i32 %capacity, 0");
            Line("  %large = icmp sgt i32 %capacity, 1073741823");
            Line("  %double = shl i32 %capacity, 1");
            Line("  %bounded = select i1 %large, i32 2147483647, i32 %double");
            // Match familiar List growth for this prototype; capacity is an observable policy.
            Line("  %new_capacity = select i1 %zero, i32 4, i32 %bounded");
            Line("  %wide_capacity = zext i32 %new_capacity to i64");
            Line($"  %bytes = mul i64 %wide_capacity, {size}");
            Line("  br i1 %zero, label %allocate, label %relocate");
            Line("allocate:");
            Line(size == 0 ? "  %initial = getelementptr i8, ptr @sharpest_zst, i64 0"
                : "  %initial = call ptr @sharpest_alloc_uninit(i64 %bytes)");
            Line("  br label %install");
            Line("relocate:");
            Line(size == 0 ? "  %grown = getelementptr i8, ptr @sharpest_zst, i64 0"
                : "  %grown = call ptr @sharpest_realloc(ptr %data, i64 %bytes)");
            Line("  br label %install");
            Line("install:");
            Line("  %allocation = phi ptr [ %initial, %allocate ], [ %grown, %relocate ]");
            Line("  %with_data = insertvalue %sharpest.list %old, ptr %allocation, 0");
            Line("  %resized = insertvalue %sharpest.list %with_data, i32 %new_capacity, 2");
            Line("  store %sharpest.list %resized, ptr %list");
            Line("  br label %append");
            Line("append:");
            Line("  %storage = phi ptr [ %data, %entry ], [ %allocation, %install ]");
            Line("  %offset = zext i32 %count to i64");
            Line($"  %slot = getelementptr {element}, ptr %storage, i64 %offset");
            Line($"  store {element} %value, ptr %slot");
            Line("  %next = add nuw nsw i32 %count, 1");
            Line("  %length_slot = getelementptr %sharpest.list, ptr %list, i32 0, i32 1");
            Line("  store i32 %next, ptr %length_slot");
            Line("  ret void");
            Line("}");
        }
    }

    private void EmitIteratorDropHelpers()
    {
        foreach (var (iterator, id) in iterators)
        {
            Line($"define internal void @sharpest_drop_iterator{id}(%sharpest.iterator %iterator) {{");
            if (TargetLayout.Get(iterator.ElementType).Size == 0)
            {
                Line("  ret void");
                Line("}");
                continue;
            }
            Line("entry:");
            Line("  %data = extractvalue %sharpest.iterator %iterator, 0");
            Line("  %length = extractvalue %sharpest.iterator %iterator, 1");
            Line("  %next = extractvalue %sharpest.iterator %iterator, 2");
            Line("  %empty = icmp eq ptr %data, null");
            Line("  br i1 %empty, label %done, label %release");
            if (!iterator.ElementType.IsCopy)
            {
                var element = iterator.ElementType;
                // Begin at the cursor. Already yielded elements belong to their new owners.
                Line("release:");
                Line("  br label %check");
                Line("check:");
                Line("  %index = phi i32 [ %next, %release ], [ %following, %element ]");
                Line("  %more = icmp ult i32 %index, %length");
                Line("  br i1 %more, label %element, label %free");
                Line("element:");
                Line("  %offset = zext i32 %index to i64");
                Line($"  %slot = getelementptr {Type(element)}, ptr %data, i64 %offset");
                if (element == TypeSymbol.String)
                    Line("  call void @sharpest_drop_string(ptr %slot)");
                else if (element is VariantTypeSymbol variant)
                    Line($"  call void @sharpest_drop_variant{variant.Id}(ptr %slot)");
                else if (element is ArrayTypeSymbol)
                    DropAt(element, "%slot");
                else
                {
                    var named = (NamedTypeSymbol)element;
                    if (!named.IsStruct) Line("  %value = load ptr, ptr %slot");
                    Line($"  call void @sharpest_drop_type{named.Id}(ptr {(named.IsStruct ? "%slot" : "%value")})");
                }
                Line("  %following = add nuw i32 %index, 1");
                Line("  br label %check");
            }
            Line(iterator.ElementType.IsCopy ? "release:" : "free:");
            Line("  call void @sharpest_drop(ptr %data)");
            Line("  br label %done");
            Line("done:");
            Line("  ret void");
            Line("}");
        }
    }

    private void EmitVariantDropHelpers(IEnumerable<VariantTypeSymbol> types)
    {
        foreach (var type in types)
        {
            register = 0;
            Line($"define internal void @sharpest_drop_variant{type.Id}(ptr %value) {{");
            Line("entry:");
            if (type.UsesNullNiche) DropAt(type.ValueType, "%value");
            else
            {
                var layout = TargetLayout.GetVariant(type);
                var tag = layout.Niche is { } niche
                    ? Register($"select i1 {VariantMatches(type, "%value", niche.DataTag)}, i8 {niche.DataTag}, i8 {(type.IsOption ? 0 : 3 - niche.DataTag)}")
                    : Register("load i8, ptr %value");
                var arms = new[] { (Tag: 1, Type: type.ValueType), (Tag: 2, Type: type.ErrorType) }
                    .Where(a => a.Type is { IsCopy: false }).ToArray();
                Line($"  switch i8 {tag}, label %done [ {string.Join(" ", arms.Select(a => $"i8 {a.Tag}, label %arm{a.Tag}"))} ]");
                foreach (var arm in arms)
                {
                    Line($"arm{arm.Tag}:");
                    DropAt(arm.Type!, VariantPayload(type, "%value", arm.Tag));
                    Line("  br label %done");
                }
                Line("done:");
            }
            Line("  ret void");
            Line("}");
        }
    }

    private string ByteOffset(string address, int offset) => offset == 0 ? address
        : Register($"getelementptr i8, ptr {address}, i64 {offset}");

    private string VariantPayload(VariantTypeSymbol type, string address, int tag)
    {
        var layout = TargetLayout.GetVariant(type);
        return layout.Niche is { } niche ? ByteOffset(address, tag == niche.DataTag ? 0 : niche.OtherOffset)
            : Register($"getelementptr {Type(type)}, ptr {address}, i32 0, i32 1");
    }

    private string VariantMatches(VariantTypeSymbol type, string address, int tag)
    {
        if (TargetLayout.GetVariant(type).Niche is { } niche)
        {
            var scalarType = niche.Scalar.Bytes == 8 ? "ptr" : "i8";
            var sentinel = niche.Scalar.Bytes == 8 ? "null" : niche.Scalar.Value.ToString(CultureInfo.InvariantCulture);
            var value = Register($"load {scalarType}, ptr {ByteOffset(address, niche.Scalar.Offset)}");
            return Register($"icmp {(tag == niche.DataTag ? "ne" : "eq")} {scalarType} {value}, {sentinel}");
        }
        return Register($"icmp eq i8 {Register($"load i8, ptr {address}")}, {tag}");
    }

    private void StoreNiche(string address, ValueNiche niche)
    {
        var scalarType = niche.Bytes == 8 ? "ptr" : "i8";
        var value = niche.Bytes == 8 ? "null" : niche.Value.ToString(CultureInfo.InvariantCulture);
        Line($"  store {scalarType} {value}, ptr {ByteOffset(address, niche.Offset)}");
    }

    private void EmitIntoArrayHelpers()
    {
        foreach (var (list, id) in arrayConversions)
        {
            Line($"define internal %sharpest.array @sharpest_into_array{id}(%sharpest.list %list) {{");
            if (TargetLayout.Get(list.ElementType).Size == 0)
            {
                Line("  %count = extractvalue %sharpest.list %list, 1");
                Line("  %with_data = insertvalue %sharpest.array poison, ptr @sharpest_zst, 0");
                Line("  %result = insertvalue %sharpest.array %with_data, i32 %count, 1");
                Line("  ret %sharpest.array %result");
                Line("}");
                continue;
            }
            Line("entry:");
            Line("  %data = extractvalue %sharpest.list %list, 0");
            Line("  %count = extractvalue %sharpest.list %list, 1");
            Line("  %capacity = extractvalue %sharpest.list %list, 2");
            Line("  %full = icmp eq i32 %count, %capacity");
            Line("  br i1 %full, label %done, label %shrink");
            Line("shrink:");
            Line("  %empty = icmp eq i32 %count, 0");
            Line("  br i1 %empty, label %release, label %relocate");
            Line("relocate:");
            Line("  %wide_count = zext i32 %count to i64");
            Line($"  %bytes = mul i64 %wide_count, {TargetLayout.Get(list.ElementType).Size}");
            Line("  %allocation = call ptr @sharpest_realloc(ptr %data, i64 %bytes)");
            Line("  br label %done");
            Line("release:");
            Line("  call void @sharpest_drop(ptr %data)");
            Line("  br label %done");
            Line("done:");
            Line("  %result_data = phi ptr [ %data, %entry ], [ null, %release ], [ %allocation, %relocate ]");
            Line("  %with_data = insertvalue %sharpest.array poison, ptr %result_data, 0");
            Line("  %result = insertvalue %sharpest.array %with_data, i32 %count, 1");
            Line("  ret %sharpest.array %result");
            Line("}");
        }
    }

    private void EmitEntry(FunctionSymbol entry)
    {
        if (entry.Parameters.Count == 1) EmitCommandLineRuntime();
        Line("define void @sharpest_entry() {");
        var arguments = "";
        if (entry.Parameters.Count == 1)
        {
            Line("  %args = call %sharpest.array @sharpest_command_line()");
            arguments = "%sharpest.array %args";
        }
        if (entry.ReturnType == TypeSymbol.Int)
        {
            Line($"  %exit = call i32 @s{entry.Id}({arguments})");
            Line("  call void @ExitProcess(i32 %exit)");
        }
        else
        {
            Line($"  call void @s{entry.Id}({arguments})");
            Line("  call void @ExitProcess(i32 0)");
        }
        Line("  unreachable");
        Line("}");
    }

    private void EmitFunction(LirFunction function)
    {
        register = 0;
        guard = 0;
        unsignedRemainders = RangeAnalysis.UnsignedRemainders(function);
        dropStates = DropStateAnalysis.Analyze(function);
        var symbol = function.Symbol;
        var outputIndex = ReturnedOutput(symbol);
        var returnedOutput = outputIndex < 0 ? null : function.Slots.Where(s => s.IsParameter).ElementAt(outputIndex);
        // Every candidate return source can escape through the result. Writable inputs remain disjoint.
        var args = symbol.Parameters.SelectMany((p, i) => i == outputIndex ? Array.Empty<string>() : symbol.PassesListParts(i)
            ? new[] { $"ptr nocapture readonly %a{i}_data", $"i32 %a{i}_length", $"i32 %a{i}_capacity" }
            : symbol.PassesArrayParts(i) ? new[] { $"ptr nocapture readonly %a{i}_data", $"i32 %a{i}_length" }
            : new[] { $"{(p.Mode switch
        {
            ParameterMode.In => symbol.MayReturnFrom(i) ? "ptr readonly" : "ptr nocapture readonly",
            ParameterMode.Ref or ParameterMode.Out => symbol.MayReturnFrom(i) ? "ptr noalias" : "ptr noalias nocapture",
            _ => Type(p.Type)
        })} %a{i}" });
        if (UsesIndirectVariantReturn(symbol)) args = args.Prepend($"ptr noalias sret({Type(symbol.ReturnType)}) %return");
        Line($"; {symbol.FullName}");
        var inlineAttribute = symbol.NoInlining ? " noinline" : "";
        Line($"define internal {ReturnType(symbol)} @s{symbol.Id}({string.Join(", ", args)}){inlineAttribute} {{");
        Line("entry:");
        var parameters = function.Slots.Where(s => s.IsParameter).ToArray();
        payloadParameters = parameters.Where((s, i) => (symbol.PassesObjectPayload(i) || symbol.PassesArrayParts(i) || symbol.PassesListParts(i))).Select(s => s.Id).ToHashSet();
        foreach (var slot in function.Slots.Where(s => !s.IsPermissionRoot && (!s.IsBorrowed || !s.IsParameter || payloadParameters.Contains(s.Id) || s == returnedOutput)))
            Line($"  %v{slot.Id} = alloca {Type(slot.Type)}");
        foreach (var conversion in function.Blocks.SelectMany(b => b.Instructions).OfType<LirStringFromUtf8>())
        {
            Line($"  %text_count{conversion.Target.Id} = alloca i32");
            Line($"  %text_error_slot{conversion.Target.Id} = alloca i32");
        }
        var consoleScalar = function.Blocks.SelectMany(b => b.Instructions).OfType<LirConsoleWrite>()
            .FirstOrDefault(write => IntegerTypes.IsInteger(write.Source.Type))?.Source.Type;
        if (consoleScalar is not null)
            Line($"  %console_buffer = alloca [{(consoleScalar == TypeSymbol.Char ? 3 : IntegerTypes.Is64(consoleScalar) ? 20 : 11)} x i8], align 1");
        foreach (var slot in function.Slots.Where(s => s.OwnsValue || s == returnedOutput)) Clear(slot);
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i == outputIndex) continue;
            if (parameters[i].IsBorrowed)
            {
                // An in object freezes both the handle and payload for the call. Passing its
                // payload directly avoids an extra handle load across non-inlined calls.
                if (symbol.PassesArrayParts(i) || symbol.PassesListParts(i))
                {
                    var type = Type(parameters[i].Type);
                    var data = Register($"insertvalue {type} poison, ptr %a{i}_data, 0");
                    var length = Register($"insertvalue {type} {data}, i32 %a{i}_length, 1");
                    Store(parameters[i], symbol.PassesListParts(i) ? Register($"insertvalue {type} {length}, i32 %a{i}_capacity, 2") : length);
                }
                else if (payloadParameters.Contains(parameters[i].Id)) Store(parameters[i], $"%a{i}");
                else Line($"  %v{parameters[i].Id} = getelementptr {Type(parameters[i].Type)}, ptr %a{i}, i32 0");
                continue;
            }
            EmitLifetime(parameters[i], start: true);
            Store(parameters[i], $"%a{i}");
        }
        Line("  br label %b0");
        foreach (var block in function.Blocks)
        {
            Line($"b{block.Id}:");
            foreach (var instruction in block.Instructions) EmitInstruction(instruction);
            switch (block.Terminator)
            {
                case LirGoto jump: Line($"  br label %b{jump.Target}"); break;
                case LirBranch branch:
                    Line($"  br i1 {Read(branch.Condition)}, label %b{branch.WhenTrue}, label %b{branch.WhenFalse}");
                    break;
                case LirReturn { Reference: { } reference }: Line($"  ret ptr {Address(reference)}"); break;
                case LirReturn { Value: { } value }:
                    if (UsesIndirectVariantReturn(symbol))
                    {
                        // Copy the opaque representation from its live storage. Loading the
                        // whole union first can strand an aggregate phi after inlining.
                        Line($"  call void @llvm.memcpy.p0.p0.i64(ptr %return, ptr %v{value.Slot!.Id}, i64 {TargetLayout.Get(value.Type).Size}, i1 false)");
                        Line("  ret void");
                    }
                    else Line($"  ret {Type(value.Type)} {Read(value)}");
                    break;
                case LirReturn:
                    Line(returnedOutput is null ? "  ret void" : $"  ret {Type(returnedOutput.Type)} {Read(Operand.From(returnedOutput))}");
                    break;
                case LirMissingReturn or LirSwitchFallthrough or LirUnreachable: Line("  unreachable"); break;
                default: throw new InvalidOperationException("Unterminated LIR block.");
            }
        }
        Line("}");
    }

    private void EmitInstruction(LirInstruction instruction)
    {
        switch (instruction)
        {
            case LirStorageLive live:
                EmitLifetime(live.Slot, start: true);
                if (!live.Slot.Type.IsCopy) Clear(live.Slot);
                else InitializeEmptyFields(new Place(live.Slot, []));
                break;
            case LirStorageDead dead:
                if (dead.Slot.IsBorrowed) break;
                if (dead.Slot.OwnsValue && !dropStates.CanSkipDrop(dead)) Drop(dead.Slot);
                EmitLifetime(dead.Slot, start: false);
                break;
            case LirCopy copy: Store(copy.Target, Read(copy.Value)); break;
            case LirViewCopy copy: Store(copy.Target, Read(copy.Value)); break;
            case LirStaticView view: EmitStaticView(view); break;
            case LirMove move:
                if (move.Target == move.Value.Slot) break;
                var moving = Read(move.Value);
                Clear(move.Value.Slot!);
                if (!dropStates.CanSkipDrop(move)) Drop(move.Target);
                Store(move.Target, moving);
                break;
            case LirAllocate allocation:
                var objectAddress = Register($"call ptr @sharpest_alloc(i64 {TargetLayout.GetObjectPayload(allocation.ObjectType).Size})");
                Store(allocation.Target, objectAddress);
                InitializeDefaults(allocation.ObjectType, objectAddress, objectPayload: true);
                break;
            case LirDrop drop: if (!dropStates.CanSkipDrop(drop)) Drop(drop.Slot); break;
            case LirNewArray array: EmitBuffer(array.Target, array.Length, array.InitializationOverwritten); break;
            case LirStackAlloc stack: EmitStackBuffer(stack); break;
            case LirIndexOfAny search: EmitIndexOfAny(search); break;
            case LirBinarySearch search: EmitBinarySearch(search); break;
            case LirIndexOfAnyValues search: EmitIndexOfAnyValues(search); break;
            case LirSequenceEqual equal: EmitSequenceEqual(equal); break;
            case LirSpanReverse reverse: EmitSpanReverse(reverse); break;
            case LirSpanSort sort: EmitSort(sort); break;
            case LirSpanFill fill: EmitSpanFill(fill); break;
            case LirSpanCopy copy: EmitSpanCopy(copy); break;
            case LirSpanToArray copy: EmitSpanToArray(copy); break;
            case LirStringLiteral literal: EmitStringLiteral(literal); break;
            case LirConsoleReadLine input: EmitConsoleReadLine(input); break;
            case LirConsoleWrite output: EmitConsoleWrite(output); break;
            case LirStringConcat text: EmitStringConcat(text); break;
            case LirStringInterpolation text: EmitStringInterpolation(text); break;
            case LirStringSnapshot text:
                Line($"  %text_snapshot{text.Snapshot.Id} = load %sharpest.string, ptr {Address(text.Source)}");
                break;
            case LirStringAppend text:
                Line($"  call void @sharpest_append_string(ptr {Address(text.Target)}, %sharpest.string %text_snapshot{text.Suffix.Id})");
                break;
            case LirStringFromUtf8 text: EmitStringFromUtf8(text); break;
            case LirNewList list: EmitBuffer(list.Target, list.Capacity); break;
            case LirVariant variant:
                var variantType = (VariantTypeSymbol)variant.Target.Type;
                Store(variant.Target, "zeroinitializer");
                if (variant.Payload is { } payload)
                {
                    StoreAt(payload.Type, VariantPayload(variantType, $"%v{variant.Target.Id}", variant.Tag), Read(payload));
                    if (!payload.Type.IsCopy) Clear(payload.Slot!);
                }
                if (TargetLayout.GetVariant(variantType).Niche is { } encoding)
                {
                    if (variant.Tag != encoding.DataTag) StoreNiche($"%v{variant.Target.Id}", encoding.Scalar);
                }
                else Line($"  store i8 {variant.Tag}, ptr %v{variant.Target.Id}");
                break;
            case LirVariantTest test:
                Store(test.Target, VariantMatches((VariantTypeSymbol)test.Source.Type, Address(test.Source), test.Tag));
                break;
            case LirVariantAddress address:
                Line($"  %ref{address.Target.Id} = getelementptr i8, ptr {VariantPayload((VariantTypeSymbol)address.Source.Type, Address(address.Source), address.Tag)}, i64 0");
                break;
            case LirVariantPeek peek:
                if (!peek.Target.Type.IsCopy && peek.Target.Mode != ParameterMode.In)
                    throw new InvalidOperationException("Owning pattern observations require readonly guard storage.");
                var observedAddress = Address(peek.Source);
                var payloadAddress = peek.Tag == -1 ? observedAddress : VariantPayload((VariantTypeSymbol)peek.Source.Type, observedAddress, peek.Tag);
                Store(peek.Target, Register($"load {Type(peek.Target.Type)}, ptr {payloadAddress}"));
                break;
            case LirVariantUnwrap unwrap:
                var unwrapping = (VariantTypeSymbol)unwrap.Source.Type;
                var wrappedAddress = $"%v{unwrap.Source.Slot!.Id}";
                var matches = VariantMatches(unwrapping, wrappedAddress, unwrap.Tag);
                PanicIf(Register($"xor i1 {matches}, true"));
                var extracted = Register($"load {Type(unwrap.Target.Type)}, ptr {VariantPayload(unwrapping, wrappedAddress, unwrap.Tag)}");
                if (!unwrapping.IsCopy) Clear(unwrap.Source.Slot!);
                Store(unwrap.Target, extracted);
                break;
            case LirIntoIterator iteration:
                var sourceHandle = Read(iteration.Source);
                var iteratorData = Register($"extractvalue {Type(iteration.Source.Type)} {sourceHandle}, 0");
                var iteratorLength = Register($"extractvalue {Type(iteration.Source.Type)} {sourceHandle}, 1");
                var iteratorHandle = Register($"insertvalue %sharpest.iterator zeroinitializer, ptr {iteratorData}, 0");
                Store(iteration.Target, Register($"insertvalue %sharpest.iterator {iteratorHandle}, i32 {iteratorLength}, 1"));
                Clear(iteration.Source.Slot!);
                break;
            case LirIteratorHasNext next:
                var inspected = Register($"load %sharpest.iterator, ptr {Address(next.Iterator)}");
                var nextLength = Register($"extractvalue %sharpest.iterator {inspected}, 1");
                var nextIndex = Register($"extractvalue %sharpest.iterator {inspected}, 2");
                Store(next.Target, Register($"icmp ult i32 {nextIndex}, {nextLength}"));
                break;
            case LirIteratorNext next:
                var iteratorAddress = Address(next.Iterator);
                var advancing = Register($"load %sharpest.iterator, ptr {iteratorAddress}");
                var limit = Register($"extractvalue %sharpest.iterator {advancing}, 1");
                var cursor = Register($"extractvalue %sharpest.iterator {advancing}, 2");
                PanicIf(Register($"icmp uge i32 {cursor}, {limit}"));
                var buffer = Register($"extractvalue %sharpest.iterator {advancing}, 0");
                var wideCursor = Register($"zext i32 {cursor} to i64");
                var elementAddress = Register($"getelementptr {Type(next.Target.Type)}, ptr {buffer}, i64 {wideCursor}");
                var yielded = Register($"load {Type(next.Target.Type)}, ptr {elementAddress}");
                var following = Register($"add nuw i32 {cursor}, 1");
                StoreAt(next.Iterator.Type, iteratorAddress, Register($"insertvalue %sharpest.iterator {advancing}, i32 {following}, 2"));
                Store(next.Target, yielded);
                break;
            case LirIntoArray conversion:
                var converted = Register($"call %sharpest.array @sharpest_into_array{arrayConversions[(ListTypeSymbol)conversion.Source.Type]}(%sharpest.list {Read(conversion.Source)})");
                Clear(conversion.Source.Slot!);
                Store(conversion.Target, converted);
                break;
            case LirListCapacity capacity:
                var listHandle = Register($"load %sharpest.list, ptr {Address(capacity.List)}");
                Store(capacity.Target, Register($"extractvalue %sharpest.list {listHandle}, 2"));
                break;
            case LirListRemoveRange removeRange:
                Line($"  call void @sharpest_list_remove_range{lists[(ListTypeSymbol)removeRange.List.Type]}(ptr {Address(removeRange.List)}, i32 {Read(removeRange.Index)}, i32 {Read(removeRange.Count)})");
                break;
            case LirListRemoveAt remove:
                Line($"  call void @sharpest_list_remove{lists[(ListTypeSymbol)remove.List.Type]}(ptr {Address(remove.List)}, i32 {Read(remove.Index)})");
                break;
            case LirListClear clear:
                Line($"  call void @sharpest_list_clear{lists[(ListTypeSymbol)clear.List.Type]}(ptr {Address(clear.List)})");
                break;
            case LirListEnsureCapacity reserve:
                Store(reserve.Target, Register($"call i32 @sharpest_list_reserve{lists[(ListTypeSymbol)reserve.List.Type]}(ptr {Address(reserve.List)}, i32 {Read(reserve.Capacity)})"));
                break;
            case LirListSetCapacity setCapacity:
                Line($"  call void @sharpest_list_set_capacity{lists[(ListTypeSymbol)setCapacity.List.Type]}(ptr {Address(setCapacity.List)}, i32 {Read(setCapacity.Capacity)})");
                break;
            case LirListTrimExcess trim:
                Line($"  call void @sharpest_list_trim{lists[(ListTypeSymbol)trim.List.Type]}(ptr {Address(trim.List)})");
                break;
            case LirListInsert insert:
                Line($"  call void @sharpest_list_insert{lists[(ListTypeSymbol)insert.List.Type]}(ptr {Address(insert.List)}, i32 {Read(insert.Index)}, {Type(insert.Item.Type)} {Read(insert.Item)})");
                if (!insert.Item.Type.IsCopy && insert.Item.Slot is { } inserted) Clear(inserted);
                break;
            case LirListAddRange add: EmitListAddRange(add); break;
            case LirListInsertRange insert: EmitListInsertRange(insert); break;
            case LirCollectionCopy copy: EmitCollectionCopy(copy); break;
            case LirListInitializeCount initialized:
                var initializedLength = Register($"getelementptr %sharpest.list, ptr {Address(initialized.List)}, i32 0, i32 1");
                Line($"  store i32 {Read(initialized.Count)}, ptr {initializedLength}");
                break;
            case LirListAdd add:
                Line($"  call void @sharpest_list_add{lists[(ListTypeSymbol)add.List.Type]}(ptr {Address(add.List)}, {Type(add.Value.Type)} {Read(add.Value)})");
                if (!add.Value.Type.IsCopy && add.Value.Slot is { } added) Clear(added);
                break;
            case LirViewUse: break;
            case LirRangeEndpoint endpoint:
                PanicIf(Register($"icmp slt i32 {Read(endpoint.Value)}, 0"));
                break;
            case LirNewView view:
                var original = LoadArrayHeader(Address(view.Source));
                var originalLength = Register($"extractvalue %sharpest.array {original}, 1");
                var start = Read(view.Start);
                string remaining;
                if (view.ReverseRange)
                {
                    var empty = Register($"icmp eq i32 {originalLength}, 0");
                    var invalidEmptyStart = Register($"icmp ne i32 {start}, -1");
                    var invalidStart = Register($"icmp uge i32 {start}, {originalLength}");
                    PanicIf(Register($"select i1 {empty}, i1 {invalidEmptyStart}, i1 {invalidStart}"));
                    // The validated inclusive end is -1 for empty input, otherwise at most Count - 1.
                    remaining = Register($"add i32 {start}, 1");
                }
                else
                {
                    PanicIf(Register($"icmp ugt i32 {start}, {originalLength}"));
                    remaining = Register($"sub i32 {originalLength}, {start}");
                }
                var viewLength = view.Length is { } explicitLength ? Read(explicitLength) : remaining;
                if (view.Length is not null) PanicIf(Register($"icmp ugt i32 {viewLength}, {remaining}"));
                if (view.ReverseRange) start = Register($"sub i32 {remaining}, {viewLength}");
                var originalData = Register($"extractvalue %sharpest.array {original}, 0");
                var wideStart = Register($"zext i32 {start} to i64");
                var viewData = Register($"getelementptr {Type(((SpanTypeSymbol)view.Target.Type).ElementType)}, ptr {originalData}, i64 {wideStart}");
                var viewHandle = Register($"insertvalue %sharpest.array poison, ptr {viewData}, 0");
                Store(view.Target, Register($"insertvalue %sharpest.array {viewHandle}, i32 {viewLength}, 1"));
                break;
            case LirArrayLength length:
                if (length.Array.Type is IteratorTypeSymbol)
                {
                    var remainingHandle = Register($"load %sharpest.iterator, ptr {Address(length.Array)}");
                    var remainingEnd = Register($"extractvalue %sharpest.iterator {remainingHandle}, 1");
                    var remainingStart = Register($"extractvalue %sharpest.iterator {remainingHandle}, 2");
                    Store(length.Target, Register($"sub i32 {remainingEnd}, {remainingStart}"));
                }
                else
                {
                    var handle = LoadArrayHeader(Address(length.Array));
                    Store(length.Target, Register($"extractvalue %sharpest.array {handle}, 1"));
                }
                break;
            case LirElementAddress element:
                var arrayHandle = LoadArrayHeader(Address(element.Array));
                var count = Register($"extractvalue %sharpest.array {arrayHandle}, 1");
                var index = Read(element.Index);
                if (!element.BoundsProven) PanicIf(Register($"icmp uge i32 {index}, {count}"));
                var data = Register($"extractvalue %sharpest.array {arrayHandle}, 0");
                var offset = Register($"zext i32 {index} to i64");
                Line($"  %ref{element.Target.Id} = getelementptr {Type(element.Target.Type)}, ptr {data}, i64 {offset}");
                break;
            case LirPlaceAddress address:
                Line($"  %ref{address.Target.Id} = getelementptr i8, ptr {Address(address.Source)}, i64 0");
                break;
            case LirReferencePhi phi:
                Line($"  %ref{phi.Target.Id} = phi ptr [ %ref{phi.WhenTrue.Id}, %b{phi.TrueBlock} ], [ %ref{phi.WhenFalse.Id}, %b{phi.FalseBlock} ]");
                break;
            case LirBorrowStart or LirBorrowActivate or LirBorrowEnd: break;
            case LirSizeOf size:
                Store(size.Target, TargetLayout.Get(size.OperandType).Size.ToString(System.Globalization.CultureInfo.InvariantCulture));
                break;
            case LirDefault defaultValue:
                Store(defaultValue.Target, "zeroinitializer");
                InitializeDefaults(defaultValue.Target.Type, $"%v{defaultValue.Target.Id}");
                break;
            case LirLoad load:
                var source = Address(load.Source);
                var loaded = Register($"load {Type(load.Source.Type)}, ptr {source}");
                if (!load.Source.Type.IsCopy)
                {
                    Line($"  store {Type(load.Source.Type)} {Empty(load.Source.Type)}, ptr {source}");
                    if (!dropStates.CanSkipDrop(load)) Drop(load.Target);
                }
                Store(load.Target, loaded);
                break;
            case LirStore store:
                var targetAddress = Address(store.Target);
                if (!store.IsInitialization && !store.Value.Type.IsCopy && !dropStates.CanSkipDrop(store))
                {
                    DropAt(store.Value.Type, targetAddress);
                }
                StoreAt(store.Value.Type, targetAddress, Read(store.Value));
                if (!store.Value.Type.IsCopy && store.Value.Slot is { } moved) Clear(moved);
                break;
            case LirUnary unary:
                var operand = Read(unary.Operand);
                if (unary.Operator == UnaryOperator.PanicIfTrue)
                {
                    EmitOverflowGuard(operand);
                    Store(unary.Target, "false");
                    break;
                }
                if (EmitFloatingUnary(unary, operand)) break;
                if (EmitBitCount(unary, operand)) break;
                if (unary.IsChecked && unary.Operator == UnaryOperator.Negate)
                {
                    EmitCheckedArithmetic(unary.Target, BinaryOperator.Subtract, "0", operand);
                    break;
                }
                var operandType = Type(unary.Operand.Type);
                if (unary.IsChecked && unary.Operator is UnaryOperator.NarrowByte or UnaryOperator.NarrowChar or
                    UnaryOperator.NarrowSByte or UnaryOperator.NarrowShort or UnaryOperator.NarrowUShort or
                    UnaryOperator.ToUInt32 or UnaryOperator.ToInt32 or UnaryOperator.ToUInt64 or UnaryOperator.ToInt64)
                {
                    var storage = IntegerTypes.Storage(unary.Target.Type);
                    if (IntegerTypes.Is64(storage) && IntegerTypes.IsUnsigned(storage))
                    {
                        if (IntegerTypes.IsSigned(IntegerTypes.Storage(unary.Operand.Type)))
                            EmitOverflowGuard(Register($"icmp slt {operandType} {operand}, 0"));
                    }
                    else if (IntegerTypes.Is64(storage))
                    {
                        if (IntegerTypes.Is64(unary.Operand.Type) && IntegerTypes.IsUnsigned(unary.Operand.Type))
                            EmitOverflowGuard(Register($"icmp slt i64 {operand}, 0"));
                    }
                    else if (operandType == "i32" && storage == TypeSymbol.UInt)
                        EmitOverflowGuard(Register($"icmp slt i32 {operand}, 0"));
                    else
                    {
                        var minimum = IntegerTypes.IsUnsigned(unary.Operand.Type) ? 0 : IntegerTypes.Minimum(storage);
                        var width = IntegerTypes.Maximum(storage) - minimum;
                        var rangeOffset = minimum == 0 ? operand : Register($"sub {operandType} {operand}, {minimum}");
                        EmitOverflowGuard(Register($"icmp ugt {operandType} {rangeOffset}, {width}"));
                    }
                }
                var value = unary.Operator switch
                {
                    UnaryOperator.Identity => operand,
                    UnaryOperator.ToInt64 or UnaryOperator.ToUInt64 => operandType == "i64" ? operand
                        : Register($"{(IntegerTypes.IsUInt(unary.Operand.Type) ? "zext" : "sext")} i32 {operand} to i64"),
                    UnaryOperator.ToUInt32 or UnaryOperator.ToInt32 => operandType == "i64" ? Register($"trunc i64 {operand} to i32") : operand,
                    UnaryOperator.Negate => Register($"sub {operandType} 0, {operand}"),
                    UnaryOperator.Not => Register($"xor i1 {operand}, true"),
                    UnaryOperator.Complement => Register($"xor {operandType} {operand}, -1"),
                    UnaryOperator.WidenSByte => Register($"sext i8 {operand} to i32"),
                    UnaryOperator.WidenShort => Register($"sext i16 {operand} to i32"),
                    UnaryOperator.WidenUShort => Register($"zext i16 {operand} to i32"),
                    UnaryOperator.NarrowSByte => Register($"trunc {operandType} {operand} to i8"),
                    UnaryOperator.NarrowShort or UnaryOperator.NarrowUShort => Register($"trunc {operandType} {operand} to i16"),
                    UnaryOperator.WidenByte => Register($"zext i8 {operand} to i32"),
                    UnaryOperator.NarrowByte => Register($"trunc {operandType} {operand} to i8"),
                    UnaryOperator.WidenChar => Register($"zext i16 {operand} to i32"),
                    UnaryOperator.NarrowChar => Register($"trunc {operandType} {operand} to i16"),
                    _ => throw new InvalidOperationException()
                };
                Store(unary.Target, value);
                break;
            case LirBinary binary: EmitBinary(binary); break;
            case LirCall call:
                var outputIndex = ReturnedOutput(call.Function);
                var arguments = call.Arguments.SelectMany((a, i) => i == outputIndex ? Array.Empty<string>()
                    : call.Function.NativeImport is not null && !NativeAbi.HasValueStructs(call.Function) && a.Type is SpanTypeSymbol ? NativeBufferParts(a.Value!.Value, call.Function.Parameters[i].NativePointerOnly)
                    : call.Function.PassesArrayParts(i) || call.Function.PassesListParts(i)
                    ? ArrayParts(a.Reference!) : new[] { a.Reference is { } reference
                    ? $"ptr {(call.Function.PassesObjectPayload(i)
                        ? Register($"load ptr, ptr {Address(reference)}") : Address(reference))}"
                    : $"{Type(a.Type)} {Read(a.Value!.Value)}" }).ToArray();
                foreach (var argument in call.Arguments.Where(a => a.Value is { Type.IsCopy: false } value && value.Type is not SpanTypeSymbol))
                    Clear(argument.Value!.Value.Slot!);
                // All argument expressions are already evaluated. The callee receives an empty
                // owning slot; its first assignment must never drop uninitialized caller bytes.
                for (var i = 0; i < call.Arguments.Count; i++)
                    if (call.Function.Parameters[i].Mode == ParameterMode.Out && !call.Function.Parameters[i].Type.IsCopy)
                    {
                        var output = call.Arguments[i].Reference!;
                        var address = Address(output);
                        if (!dropStates.CanSkipOutputDrop(call, i)) DropAt(output.Type, address);
                        StoreAt(output.Type, address, Empty(output.Type));
                    }
                // Lowering gives every value-returning call a fresh temporary, disjoint
                // from its arguments and any later assignment destination.
                if (UsesIndirectVariantReturn(call.Function))
                    arguments = arguments.Prepend($"ptr sret({Type(call.Function.ReturnType)}) %v{call.Target!.Id}").ToArray();
                var callee = call.Callable is { } callable ? Read(callable) : call.Function.NativeImport is { } import
                    ? NativeAbi.HasValueStructs(call.Function) ? $"@sharpest_import_{call.Function.Id}" : Register($"load ptr, ptr @__imp_{import.EntryPoint}") : $"@s{call.Function.Id}";
                var invocation = $"call {ReturnType(call.Function)} {callee}({string.Join(", ", arguments)})";
                if (UsesIndirectVariantReturn(call.Function)) { Line($"  {invocation}"); break; }
                if (outputIndex >= 0)
                {
                    var output = call.Arguments[outputIndex].Reference!;
                    StoreAt(output.Type, Address(output), Register(invocation));
                }
                else if (call.ReferenceTarget is { } referenceTarget) Line($"  %ref{referenceTarget.Id} = {invocation}");
                else if (call.Target is { } target) Store(target, Register(invocation));
                else Line($"  {invocation}");
                break;
            case LirFunctionAddress address:
                Store(address.Target, $"@s{address.Function.Id}");
                break;
            default: throw new InvalidOperationException($"Unhandled LIR instruction {instruction.GetType().Name}.");
        }
    }

    private string[] NativeBufferParts(Operand source, bool pointerOnly)
    {
        var handle = Read(source);
        var data = $"ptr {Register($"extractvalue {Type(source.Type)} {handle}, 0")}";
        return pointerOnly ? [data] : [data, $"i32 {Register($"extractvalue {Type(source.Type)} {handle}, 1")}"];
    }

    private string[] ArrayParts(Place source)
    {
        var type = Type(source.Type);
        var handle = Register($"load {type}, ptr {Address(source)}");
        var data = Register($"extractvalue {type} {handle}, 0");
        var length = Register($"extractvalue {type} {handle}, 1");
        return source.Type is ListTypeSymbol
            ? [$"ptr {data}", $"i32 {length}", $"i32 {Register($"extractvalue {type} {handle}, 2")}"]
            : [$"ptr {data}", $"i32 {length}"];
    }

    private static bool UsesIndirectVariantReturn(FunctionSymbol function) =>
        function.ReturnMode == ParameterMode.Value && function.ReturnType is VariantTypeSymbol &&
        TargetLayout.Get(function.ReturnType).Size > 8;

    private static string ReturnType(FunctionSymbol function) => function.ReturnMode != ParameterMode.Value ? "ptr" :
        UsesIndirectVariantReturn(function) ? "void" : Type(ReturnedOutput(function) is var output && output >= 0
            ? function.Parameters[output].Type : function.ReturnType);

    private void Drop(Slot slot)
    {
        if (!slot.IsStackBuffer) DropAt(slot.Type, $"%v{slot.Id}");
        Clear(slot);
    }

    private void DropAt(TypeSymbol type, string address)
    {
        if (type.IsCopy || type is SequenceTypeSymbol sequence && TargetLayout.Get(sequence.ElementType).Size == 0) return;
        if (type == TypeSymbol.String) { Line($"  call void @sharpest_drop_string(ptr {address})"); return; }
        if (type is VariantTypeSymbol variant)
        {
            Line($"  call void @sharpest_drop_variant{variant.Id}(ptr {address})");
            return;
        }
        if (type is IteratorTypeSymbol iterator)
        {
            var value = Register($"load %sharpest.iterator, ptr {address}");
            Line($"  call void @sharpest_drop_iterator{iterators[iterator]}(%sharpest.iterator {value})");
            return;
        }
        if (type is SequenceTypeSymbol owned && !owned.ElementType.IsCopy)
        {
            var handle = Register($"load %sharpest.array, ptr {address}");
            Line($"  call void @sharpest_drop_array{ownedArrays[owned]}(%sharpest.array {handle})");
            return;
        }
        if (type is ArrayTypeSymbol or ListTypeSymbol)
        {
            var data = Register($"load ptr, ptr {address}");
            Line($"  call void @sharpest_drop(ptr {data})");
            return;
        }
        var named = (NamedTypeSymbol)type;
        var argument = named.IsStruct ? address : Register($"load ptr, ptr {address}");
        Line($"  call void @sharpest_drop_type{named.Id}(ptr {argument})");
    }

    private static string Empty(TypeSymbol type) => type is SequenceTypeSymbol or IteratorTypeSymbol or VariantTypeSymbol or StringTypeSymbol or NamedTypeSymbol { IsStruct: true } ? "zeroinitializer" : "null";
    private void Clear(Slot slot) => Store(slot, Empty(slot.Type));

    private void PanicIf(string condition)
    {
        var id = guard++;
        Line($"  br i1 {condition}, label %panic{id}, label %ok{id}");
        Line($"panic{id}:");
        Line("  call void @ExitProcess(i32 70)");
        Line("  unreachable");
        Line($"ok{id}:");
    }

    private void EmitStackBuffer(LirStackAlloc stack)
    {
        var length = Read(stack.Length);
        PanicIf(Register($"icmp slt i32 {length}, 0"));
        var element = ((ArrayTypeSymbol)stack.Target.Type).ElementType;
        var layout = TargetLayout.Get(element);
        var data = "@sharpest_zst";
        if (layout.Size != 0)
        {
            var wide = Register($"zext i32 {length} to i64");
            data = Register($"alloca {Type(element)}, i64 {wide}, align {layout.Alignment}");
            var bytes = Register($"mul i64 {wide}, {layout.Size}");
            if (!stack.InitializationOverwritten)
                Line($"  call void @llvm.memset.p0.i64(ptr align {layout.Alignment} {data}, i8 0, i64 {bytes}, i1 false)");
        }
        var header = Register($"insertvalue %sharpest.array poison, ptr {data}, 0");
        Store(stack.Target, Register($"insertvalue %sharpest.array {header}, i32 {length}, 1"));
    }

    private void EmitBuffer(Slot target, Operand requested, bool initializationOverwritten = false)
    {
        var length = Read(requested);
        PanicIf(Register($"icmp slt i32 {length}, 0"));
        if (TargetLayout.Get(((SequenceTypeSymbol)target.Type).ElementType).Size == 0)
        {
            var zeroType = Type(target.Type);
            var zeroData = Register($"insertvalue {zeroType} poison, ptr @sharpest_zst, 0");
            var zeroLength = Register($"insertvalue {zeroType} {zeroData}, i32 {(target.Type is ListTypeSymbol ? "0" : length)}, 1");
            Store(target, target.Type is ListTypeSymbol ? Register($"insertvalue {zeroType} {zeroLength}, i32 {length}, 2") : zeroLength);
            return;
        }
        var id = guard++;
        var empty = Register($"icmp eq i32 {length}, 0");
        Line($"  br i1 {empty}, label %array_empty{id}, label %array_alloc{id}");
        Line($"array_empty{id}:");
        Line($"  br label %array_done{id}");
        Line($"array_alloc{id}:");
        var wide = Register($"zext i32 {length} to i64");
        var size = TargetLayout.Get(((SequenceTypeSymbol)target.Type).ElementType).Size;
        var bytes = Register($"mul i64 {wide}, {size}");
        var allocation = Register($"call ptr @{(target.Type is ListTypeSymbol || initializationOverwritten ? "sharpest_alloc_uninit" : "sharpest_alloc")}(i64 {bytes})");
        var element = ((SequenceTypeSymbol)target.Type).ElementType;
        if (target.Type is ArrayTypeSymbol && !initializationOverwritten && HasNonzeroDefault(element))
        {
            Line($"  br label %array_init{id}");
            Line($"array_init{id}:");
            var cursor = Register($"phi i64 [ 0, %array_alloc{id} ], [ %array_next{id}, %array_init{id} ]");
            var slot = Register($"getelementptr {Type(element)}, ptr {allocation}, i64 {cursor}");
            InitializeDefaults(element, slot);
            Line($"  %array_next{id} = add nuw i64 {cursor}, 1");
            var more = Register($"icmp ult i64 %array_next{id}, {wide}");
            Line($"  br i1 {more}, label %array_init{id}, label %array_done{id}");
        }
        else Line($"  br label %array_done{id}");
        Line($"array_done{id}:");
        var allocatedBlock = target.Type is ArrayTypeSymbol && !initializationOverwritten && HasNonzeroDefault(element) ? $"array_init{id}" : $"array_alloc{id}";
        var data = Register($"phi ptr [ null, %array_empty{id} ], [ {allocation}, %{allocatedBlock} ]");
        var handleType = Type(target.Type);
        var handle = Register($"insertvalue {handleType} poison, ptr {data}, 0");
        var withLength = Register($"insertvalue {handleType} {handle}, i32 {(target.Type is ListTypeSymbol ? "0" : length)}, 1");
        Store(target, target.Type is ListTypeSymbol ? Register($"insertvalue {handleType} {withLength}, i32 {length}, 2") : withLength);
    }

    private void EmitSequenceEqual(LirSequenceEqual equal)
    {
        var left = Register($"load %sharpest.array, ptr {Address(equal.Left)}");
        var right = Register($"load %sharpest.array, ptr {Address(equal.Right)}");
        var length = Register($"extractvalue %sharpest.array {left}, 1");
        var otherLength = Register($"extractvalue %sharpest.array {right}, 1");
        var sameLength = Register($"icmp eq i32 {length}, {otherLength}");
        var id = guard++;
        Line($"  br i1 {sameLength}, label %equal_size{id}, label %equal_false{id}");
        Line($"equal_false{id}:");
        Line($"  br label %equal_done{id}");
        Line($"equal_size{id}:");
        var empty = Register($"icmp eq i32 {length}, 0");
        Line($"  br i1 {empty}, label %equal_empty{id}, label %equal_compare{id}");
        Line($"equal_empty{id}:");
        Line($"  br label %equal_done{id}");
        Line($"equal_compare{id}:");
        var pointer = Register($"extractvalue %sharpest.array {left}, 0");
        var other = Register($"extractvalue %sharpest.array {right}, 0");
        var element = ((SpanTypeSymbol)equal.Left.Type).ElementType;
        string same;
        if (equal.Equality is { } equality)
            same = Register($"call i1 @sharpest_equatable_sequence_{equality.Id}(ptr {pointer}, ptr {other}, i32 {length})");
        else if (NumericTypes.IsFloating(element))
            same = Register($"call i1 @sharpest_sequence_equal_{Type(element)}(ptr {pointer}, ptr {other}, i32 {length})");
        else
        {
            var wide = Register($"zext i32 {length} to i64");
            var bytes = Register($"mul i64 {wide}, {TargetLayout.Get(element).Size}");
            var compared = Register($"call i32 @memcmp(ptr {pointer}, ptr {other}, i64 {bytes})");
            same = Register($"icmp eq i32 {compared}, 0");
        }
        Line($"  br label %equal_done{id}");
        Line($"equal_done{id}:");
        Store(equal.Target, Register($"phi i1 [ false, %equal_false{id} ], [ true, %equal_empty{id} ], [ {same}, %equal_compare{id} ]"));
    }

    private void EmitSpanReverse(LirSpanReverse reverse)
    {
        var element = ((SpanTypeSymbol)reverse.TargetView.Type).ElementType;
        if (TargetLayout.Get(element).Size == 0) return;
        var view = Register($"load %sharpest.array, ptr {Address(reverse.TargetView)}");
        var length = Register($"extractvalue %sharpest.array {view}, 1");
        var count = Register($"zext i32 {length} to i64");
        var half = Register($"lshr i64 {count}, 1");
        var empty = Register($"icmp eq i64 {half}, 0");
        var id = guard++;
        Line($"  br i1 {empty}, label %reverse_done{id}, label %reverse_start{id}");
        Line($"reverse_start{id}:");
        var data = Register($"extractvalue %sharpest.array {view}, 0");
        var last = Register($"sub i64 {count}, 1");
        Line($"  br label %reverse_loop{id}");
        Line($"reverse_loop{id}:");
        var index = $"%reverse_index{id}";
        var next = $"%reverse_next{id}";
        Line($"  {index} = phi i64 [ 0, %reverse_start{id} ], [ {next}, %reverse_loop{id} ]");
        var opposite = Register($"sub i64 {last}, {index}");
        var left = Register($"getelementptr {Type(element)}, ptr {data}, i64 {index}");
        var right = Register($"getelementptr {Type(element)}, ptr {data}, i64 {opposite}");
        // Read both complete values before either write. This exclusive permutation
        // transfers owned payloads without cloning, dropping, or exposing an empty slot.
        var first = Register($"load {Type(element)}, ptr {left}");
        var second = Register($"load {Type(element)}, ptr {right}");
        StoreAt(element, left, second);
        StoreAt(element, right, first);
        Line($"  {next} = add i64 {index}, 1");
        var done = Register($"icmp eq i64 {next}, {half}");
        Line($"  br i1 {done}, label %reverse_done{id}, label %reverse_loop{id}");
        Line($"reverse_done{id}:");
    }

    private void EmitSpanFill(LirSpanFill fill)
    {
        var element = ((SpanTypeSymbol)fill.TargetView.Type).ElementType;
        if (TargetLayout.Get(element).Size == 0) return;
        var view = Register($"load %sharpest.array, ptr {Address(fill.TargetView)}");
        var length = Register($"extractvalue %sharpest.array {view}, 1");
        var count = Register($"zext i32 {length} to i64");
        var value = Read(fill.Value);
        var empty = Register($"icmp eq i32 {length}, 0");
        var id = guard++;
        Line($"  br i1 {empty}, label %fill_done{id}, label %fill_start{id}");
        Line($"fill_start{id}:");
        var data = Register($"extractvalue %sharpest.array {view}, 0");
        Line($"  br label %fill_loop{id}");
        Line($"fill_loop{id}:");
        var index = $"%fill_index{id}";
        var next = $"%fill_next{id}";
        Line($"  {index} = phi i64 [ 0, %fill_start{id} ], [ {next}, %fill_loop{id} ]");
        var address = Register($"getelementptr {Type(element)}, ptr {data}, i64 {index}");
        Line($"  store {Type(element)} {value}, ptr {address}");
        Line($"  {next} = add i64 {index}, 1");
        var done = Register($"icmp eq i64 {next}, {count}");
        Line($"  br i1 {done}, label %fill_done{id}, label %fill_loop{id}");
        Line($"fill_done{id}:");
    }

    private void EmitSpanCopy(LirSpanCopy copy)
    {
        var source = Register($"load %sharpest.array, ptr {Address(copy.Source)}");
        var target = Register($"load %sharpest.array, ptr {Address(copy.TargetView)}");
        var length = Register($"extractvalue %sharpest.array {source}, 1");
        var capacity = Register($"extractvalue %sharpest.array {target}, 1");
        var fits = Register($"icmp ule i32 {length}, {capacity}");
        var id = guard++;
        Line($"  br i1 {fits}, label %transfer_check{id}, label %transfer_fail{id}");
        Line($"transfer_fail{id}:");
        if (copy.Result is null)
        {
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
        }
        else Line($"  br label %transfer_done{id}");
        Line($"transfer_check{id}:");
        var empty = Register($"icmp eq i32 {length}, 0");
        Line($"  br i1 {empty}, label %transfer_done{id}, label %transfer_copy{id}");
        Line($"transfer_copy{id}:");
        var pointer = Register($"extractvalue %sharpest.array {source}, 0");
        var destination = Register($"extractvalue %sharpest.array {target}, 0");
        var wide = Register($"zext i32 {length} to i64");
        var bytes = Register($"mul i64 {wide}, {TargetLayout.Get(((SpanTypeSymbol)copy.Source.Type).ElementType).Size}");
        Line($"  call void @llvm.memmove.p0.p0.i64(ptr {destination}, ptr {pointer}, i64 {bytes}, i1 false)");
        Line($"  br label %transfer_done{id}");
        Line($"transfer_done{id}:");
        if (copy.Result is { } result) Store(result, fits);
    }

    private void EmitSpanToArray(LirSpanToArray copy)
    {
        var source = Register($"load %sharpest.array, ptr {Address(copy.Source)}");
        var pointer = Register($"extractvalue %sharpest.array {source}, 0");
        var length = Register($"extractvalue %sharpest.array {source}, 1");
        if (TargetLayout.Get(((ArrayTypeSymbol)copy.Target.Type).ElementType).Size == 0)
        {
            var zeroData = Register("insertvalue %sharpest.array poison, ptr @sharpest_zst, 0");
            Store(copy.Target, Register($"insertvalue %sharpest.array {zeroData}, i32 {length}, 1"));
            return;
        }
        var id = guard++;
        var empty = Register($"icmp eq i32 {length}, 0");
        Line($"  br i1 {empty}, label %copy_empty{id}, label %copy_alloc{id}");
        Line($"copy_empty{id}:");
        Line($"  br label %copy_done{id}");
        Line($"copy_alloc{id}:");
        var wide = Register($"zext i32 {length} to i64");
        var size = TargetLayout.Get(((ArrayTypeSymbol)copy.Target.Type).ElementType).Size;
        var bytes = Register($"mul i64 {wide}, {size}");
        var allocation = Register($"call ptr @sharpest_alloc_uninit(i64 {bytes})");
        // The fresh destination cannot overlap the borrowed source. Publish only after copying.
        Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {allocation}, ptr {pointer}, i64 {bytes}, i1 false)");
        Line($"  br label %copy_done{id}");
        Line($"copy_done{id}:");
        var data = Register($"phi ptr [ null, %copy_empty{id} ], [ {allocation}, %copy_alloc{id} ]");
        var handle = Register($"insertvalue %sharpest.array poison, ptr {data}, 0");
        Store(copy.Target, Register($"insertvalue %sharpest.array {handle}, i32 {length}, 1"));
    }

    private void EmitBinary(LirBinary binary)
    {
        var unsigned = IntegerTypes.IsUnsigned(binary.Left.Type);
        var operandType = Type(binary.Left.Type);
        var left = Read(binary.Left);
        var right = Read(binary.Right);
        if (EmitBitRotation(binary, left, right)) return;
        if (NumericTypes.IsFloating(binary.Left.Type))
        {
            EmitFloatingBinary(binary, left, right);
            return;
        }
        if (binary.IsChecked && binary.Operator is BinaryOperator.Add or BinaryOperator.Subtract or BinaryOperator.Multiply)
        {
            EmitCheckedArithmetic(binary.Target, binary.Operator, left, right);
            return;
        }
        if (binary.Operator is BinaryOperator.Divide or BinaryOperator.Remainder)
        {
            var divisorIsConstant = binary.Right.Slot is null;
            var needsZeroCheck = !divisorIsConstant || binary.Right.Constant == 0;
            var needsOverflowCheck = !unsigned && (!divisorIsConstant || binary.Right.Constant == -1);
            if (needsZeroCheck || needsOverflowCheck)
            {
                var invalid = needsZeroCheck
                    ? Register($"icmp eq {operandType} {right}, 0")
                    : "false";
                if (needsOverflowCheck)
                {
                    var minimum = Register($"icmp eq {operandType} {left}, {IntegerTypes.Minimum(IntegerTypes.Storage(binary.Left.Type))}");
                    var negativeOne = divisorIsConstant ? "true" : Register($"icmp eq {operandType} {right}, -1");
                    var overflow = Register($"and i1 {minimum}, {negativeOne}");
                    invalid = needsZeroCheck ? Register($"or i1 {invalid}, {overflow}") : overflow;
                }
                var id = guard++;
                Line($"  br i1 {invalid}, label %panic{id}, label %ok{id}");
                Line($"panic{id}:");
                Line("  call void @ExitProcess(i32 70)");
                Line("  unreachable");
                Line($"ok{id}:");
            }
        }
        if (binary.Operator is BinaryOperator.ShiftLeft or BinaryOperator.ShiftRight or BinaryOperator.UnsignedShiftRight)
        {
            right = Register($"and i32 {right}, {(operandType == "i64" ? 63 : 31)}");
            if (operandType == "i64") right = Register($"zext i32 {right} to i64");
        }
        var opcode = binary.Operator switch
        {
            BinaryOperator.Add => "add", BinaryOperator.Subtract => "sub", BinaryOperator.Multiply => "mul",
            BinaryOperator.Divide => unsigned ? "udiv" : "sdiv",
            BinaryOperator.Remainder when unsigned || unsignedRemainders.Contains(binary) => "urem",
            BinaryOperator.Remainder => "srem",
            BinaryOperator.ShiftLeft => "shl", BinaryOperator.ShiftRight => unsigned ? "lshr" : "ashr", BinaryOperator.UnsignedShiftRight => "lshr",
            BinaryOperator.BitAnd => "and", BinaryOperator.BitOr => "or", BinaryOperator.BitXor => "xor",
            BinaryOperator.Equal => "icmp eq", BinaryOperator.NotEqual => "icmp ne",
            BinaryOperator.Less => unsigned ? "icmp ult" : "icmp slt", BinaryOperator.LessOrEqual => unsigned ? "icmp ule" : "icmp sle",
            BinaryOperator.Greater => unsigned ? "icmp ugt" : "icmp sgt", BinaryOperator.GreaterOrEqual => unsigned ? "icmp uge" : "icmp sge",
            _ => throw new InvalidOperationException("Short-circuit operator was not lowered.")
        };
        Store(binary.Target, Register($"{opcode} {Type(binary.Left.Type)} {left}, {right}"));
    }

    private void InitializeEmptyFields(Place place)
    {
        if (place.Type is not NamedTypeSymbol { IsStruct: true } named) return;
        if (named.Fields.Count == 0) Line($"  store {Type(named)} zeroinitializer, ptr {Address(place)}");
        else foreach (var field in named.Fields) InitializeEmptyFields(place.Field(field));
    }

    private void EmitLifetime(Slot slot, bool start) =>
        Line($"  call void @llvm.lifetime.{(start ? "start" : "end")}.p0(i64 {TargetLayout.Get(slot.Type).Size}, ptr %v{slot.Id})");

    private string Read(Operand value) => value.Slot is { } slot
        ? Register($"load {Type(value.Type)}, ptr %v{slot.Id}")
        : value.Type == TypeSymbol.Bool ? (value.Constant == 0 ? "false" : "true")
        : NumericTypes.IsFloating(value.Type) ? FloatingLiteral(value.Constant, value.Type)
        : value.Constant.ToString(CultureInfo.InvariantCulture);

    private void Store(Slot destination, string value) => Line($"  store {Type(destination.Type)} {value}, ptr %v{destination.Id}");

    private static bool HasNonzeroDefault(TypeSymbol type) => type switch
    {
        VariantTypeSymbol { IsOption: true } variant => TargetLayout.GetVariant(variant).Niche?.Scalar.Value is > 0,
        NamedTypeSymbol { IsStruct: true } named => named.Fields.Any(f => HasNonzeroDefault(f.Type)),
        _ => false
    };

    // Storage clearing remains all-zero and drop-safe. Logical defaults may use
    // a nonzero niche sentinel and must be installed before exposing a value.
    private void InitializeDefaults(TypeSymbol type, string address, bool objectPayload = false)
    {
        if (type is VariantTypeSymbol { IsOption: true } variant &&
            TargetLayout.GetVariant(variant).Niche is { Scalar.Value: > 0 } niche)
            StoreNiche(address, niche.Scalar);
        else if (type is NamedTypeSymbol named && (named.IsStruct || objectPayload))
            foreach (var field in named.Fields.Where(f => HasNonzeroDefault(f.Type)))
                InitializeDefaults(field.Type, Register($"getelementptr %t{named.Id}, ptr {address}, i32 0, i32 {field.Index}"));
    }

    private string LoadArrayHeader(string address)
    {
        var data = Register($"load ptr, ptr {address}");
        var lengthAddress = Register($"getelementptr %sharpest.array, ptr {address}, i32 0, i32 1");
        var length = Register($"load i32, ptr {lengthAddress}");
        var header = Register($"insertvalue %sharpest.array poison, ptr {data}, 0");
        return Register($"insertvalue %sharpest.array {header}, i32 {length}, 1");
    }

    private void StoreAt(TypeSymbol type, string address, string value)
    {
        if (type == TypeSymbol.Bool)
            Line($"  store i8 {Register($"zext i1 {value} to i8")}, ptr {address}");
        else if (type is NamedTypeSymbol { IsStruct: true, Fields.Count: > 0 } aggregate &&
            (!aggregate.IsCopy || TargetLayout.Get(aggregate).Niche is { Bytes: 1 }))
        {
            // Scalar field stores expose embedded pointers to LLVM's allocation elimination.
            foreach (var field in aggregate.Fields)
            {
                var fieldValue = Register($"extractvalue {Type(type)} {value}, {field.Index}");
                var fieldAddress = Register($"getelementptr {Type(type)}, ptr {address}, i32 0, i32 {field.Index}");
                StoreAt(field.Type, fieldAddress, fieldValue);
            }
        }
        else if (type is ArrayTypeSymbol)
        {
            // Keep array header fields visible to allocation elimination.
            var data = Register($"extractvalue {Type(type)} {value}, 0");
            var length = Register($"extractvalue {Type(type)} {value}, 1");
            Line($"  store ptr {data}, ptr {address}");
            var lengthAddress = Register($"getelementptr {Type(type)}, ptr {address}, i32 0, i32 1");
            Line($"  store i32 {length}, ptr {lengthAddress}");
        }
        else Line($"  store {Type(type)} {value}, ptr {address}");
    }

    internal static string Type(TypeSymbol type)
    {
        if (type is DelegateTypeSymbol) return "ptr";
        if (type is VariantTypeSymbol variant) return variant.UsesNullNiche ? "ptr" : $"%sharpest.variant{variant.Id}";
        if (type is IteratorTypeSymbol) return "%sharpest.iterator";
        if (type is ListTypeSymbol) return "%sharpest.list";
        if (type is SequenceTypeSymbol) return "%sharpest.array";
        if (type is EnumTypeSymbol enumeration) return Type(enumeration.UnderlyingType);
        if (type == TypeSymbol.Float) return "float";
        if (type == TypeSymbol.Double) return "double";
        if (type == TypeSymbol.Int || type == TypeSymbol.UInt) return "i32";
        if (IntegerTypes.Is64(type)) return "i64";
        if (type == TypeSymbol.Byte || type == TypeSymbol.SByte) return "i8";
        if (type == TypeSymbol.Char || type == TypeSymbol.Short || type == TypeSymbol.UShort) return "i16";
        if (type == TypeSymbol.String) return "%sharpest.string";
        if (type == TypeSymbol.Bool) return "i1";
        if (type == TypeSymbol.Void) return "void";
        if (type is NamedTypeSymbol named) return named.IsStruct ? $"%t{named.Id}" : "ptr";
        throw new ArgumentOutOfRangeException(nameof(type));
    }

    private string Address(Place place)
    {
        var address = place.AddressReference is { } reference ? $"%ref{reference.Id}" : $"%v{place.Root.Id}";
        var type = place.AddressReference?.Type ?? place.Root.Type;
        for (var i = place.AddressReference is null ? 0 : place.ReferenceDepth; i < place.Fields.Count; i++)
        {
            var owner = (NamedTypeSymbol)type;
            var pointer = owner.IsStruct ? address : Register($"load ptr, ptr {address}");
            var field = place.Fields[i];
            address = Register($"getelementptr %t{owner.Id}, ptr {pointer}, i32 0, i32 {field.Index}");
            type = field.Type;
        }
        return address;
    }

    private string Register(string instruction)
    {
        var name = $"%r{register++}";
        Line($"  {name} = {instruction}");
        return name;
    }

    private void Line(string line) => text.AppendLine(line);
}

