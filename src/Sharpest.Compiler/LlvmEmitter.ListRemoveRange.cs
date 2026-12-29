namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListRemoveRangeHelpers(LirProgram program)
    {
        var used = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirListRemoveRange>().Select(r => (ListTypeSymbol)r.List.Type).Distinct();
        foreach (var list in used)
        {
            var size = TargetLayout.Get(list.ElementType).Size;
            Line($"define internal void @sharpest_list_remove_range{lists[list]}(ptr noalias nocapture %list, i32 %index, i32 %count) {{");
            Line("entry:");
            Line("  %length_slot = getelementptr %sharpest.list, ptr %list, i32 0, i32 1");
            Line("  %length = load i32, ptr %length_slot");
            Line("  %valid_index = icmp ule i32 %index, %length");
            Line("  %available = sub i32 %length, %index");
            Line("  %valid_count = icmp ule i32 %count, %available");
            Line("  %valid = and i1 %valid_index, %valid_count");
            Line("  br i1 %valid, label %remove, label %panic");
            Line("panic:");
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
            Line("remove:");
            Line("  %nonempty = icmp ne i32 %count, 0");
            Line("  br i1 %nonempty, label %work, label %done");
            Line("work:");
            Line("  %end = add nuw nsw i32 %index, %count");
            Line("  %remaining = sub nuw nsw i32 %length, %count");
            if (size != 0)
            {
                Line("  %data = load ptr, ptr %list");
                if (!list.ElementType.IsCopy)
                {
                    Line("  br label %check");
                    Line("check:");
                    Line("  %cursor = phi i32 [ %index, %work ], [ %next, %element ]");
                    Line("  %more = icmp ult i32 %cursor, %end");
                    Line("  br i1 %more, label %element, label %suffix");
                    Line("element:");
                    Line("  %offset = zext i32 %cursor to i64");
                    Line($"  %slot = getelementptr {Type(list.ElementType)}, ptr %data, i64 %offset");
                    DropAt(list.ElementType, "%slot");
                    Line("  %next = add nuw nsw i32 %cursor, 1");
                    Line("  br label %check");
                    Line("suffix:");
                }
                Line("  %tail = sub nuw nsw i32 %length, %end");
                Line("  %has_tail = icmp ne i32 %tail, 0");
                Line("  br i1 %has_tail, label %shift, label %finish");
                Line("shift:");
                Line("  %destination_index = zext i32 %index to i64");
                Line("  %source_index = zext i32 %end to i64");
                Line($"  %destination = getelementptr {Type(list.ElementType)}, ptr %data, i64 %destination_index");
                Line($"  %source = getelementptr {Type(list.ElementType)}, ptr %data, i64 %source_index");
                Line("  %wide_tail = zext i32 %tail to i64");
                Line($"  %bytes = mul i64 %wide_tail, {size}");
                // Move the surviving suffix once; stale tail slots are outside the valid prefix.
                Line("  call void @llvm.memmove.p0.p0.i64(ptr %destination, ptr %source, i64 %bytes, i1 false)");
                Line("  br label %finish");
                Line("finish:");
            }
            Line("  store i32 %remaining, ptr %length_slot");
            Line("  br label %done");
            Line("done:");
            Line("  ret void");
            Line("}");
        }
    }
}
