namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListInsertHelpers(LirProgram program)
    {
        var used = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirListInsert>().Select(i => (ListTypeSymbol)i.List.Type).Distinct();
        foreach (var list in used)
        {
            var element = Type(list.ElementType);
            var size = TargetLayout.Get(list.ElementType).Size;
            Line($"define internal void @sharpest_list_insert{lists[list]}(ptr noalias nocapture %list, i32 %index, {element} %value) {{");
            Line("entry:");
            Line("  %old = load %sharpest.list, ptr %list");
            Line("  %data = extractvalue %sharpest.list %old, 0");
            Line("  %count = extractvalue %sharpest.list %old, 1");
            Line("  %capacity = extractvalue %sharpest.list %old, 2");
            Line("  %valid = icmp ule i32 %index, %count");
            Line("  br i1 %valid, label %check, label %panic");
            Line("check:");
            Line("  %full = icmp eq i32 %count, %capacity");
            Line("  br i1 %full, label %grow, label %insert");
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
            Line("  br label %insert");
            Line("insert:");
            Line("  %storage = phi ptr [ %data, %check ], [ %allocation, %install ]");
            Line("  %offset = zext i32 %index to i64");
            Line($"  %slot = getelementptr {element}, ptr %storage, i64 %offset");
            if (size != 0)
            {
                Line("  %tail = sub nuw nsw i32 %count, %index");
                Line("  %has_tail = icmp ne i32 %tail, 0");
                Line("  br i1 %has_tail, label %shift, label %write");
                Line("shift:");
                Line("  %following = add nuw nsw i32 %index, 1");
                Line("  %wide_following = zext i32 %following to i64");
                Line($"  %destination = getelementptr {element}, ptr %storage, i64 %wide_following");
                Line("  %wide_tail = zext i32 %tail to i64");
                Line($"  %tail_bytes = mul i64 %wide_tail, {size}");
                // Existing owners move as bytes; the insertion slot is overwritten without drop.
                Line("  call void @llvm.memmove.p0.p0.i64(ptr %destination, ptr %slot, i64 %tail_bytes, i1 false)");
                Line("  br label %write");
                Line("write:");
            }
            Line($"  store {element} %value, ptr %slot");
            Line("  %next = add nuw nsw i32 %count, 1");
            Line("  %length_slot = getelementptr %sharpest.list, ptr %list, i32 0, i32 1");
            Line("  store i32 %next, ptr %length_slot");
            Line("  ret void");
            Line("}");
        }
    }
}
