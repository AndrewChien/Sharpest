namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListRemoveAtHelpers(LirProgram program)
    {
        var used = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirListRemoveAt>().Select(r => (ListTypeSymbol)r.List.Type).Distinct();
        foreach (var list in used)
        {
            var size = TargetLayout.Get(list.ElementType).Size;
            Line($"define internal void @sharpest_list_remove{lists[list]}(ptr noalias nocapture %list, i32 %index) {{");
            Line("entry:");
            Line("  %length_slot = getelementptr %sharpest.list, ptr %list, i32 0, i32 1");
            Line("  %count = load i32, ptr %length_slot");
            Line("  %valid = icmp ult i32 %index, %count");
            Line("  br i1 %valid, label %remove, label %panic");
            Line("panic:");
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
            Line("remove:");
            Line("  %remaining = sub nuw nsw i32 %count, 1");
            if (size != 0)
            {
                Line("  %data = load ptr, ptr %list");
                Line("  %offset = zext i32 %index to i64");
                Line($"  %slot = getelementptr {Type(list.ElementType)}, ptr %data, i64 %offset");
                DropAt(list.ElementType, "%slot");
                Line("  %tail = sub nuw nsw i32 %remaining, %index");
                Line("  %has_tail = icmp ne i32 %tail, 0");
                Line("  br i1 %has_tail, label %shift, label %done");
                Line("shift:");
                Line($"  %next = getelementptr {Type(list.ElementType)}, ptr %slot, i64 1");
                Line("  %wide_tail = zext i32 %tail to i64");
                Line($"  %bytes = mul i64 %wide_tail, {size}");
                // The suffix changes ownership; its stale last slot becomes unreadable spare storage.
                Line("  call void @llvm.memmove.p0.p0.i64(ptr %slot, ptr %next, i64 %bytes, i1 false)");
                Line("  br label %done");
                Line("done:");
            }
            Line("  store i32 %remaining, ptr %length_slot");
            Line("  ret void");
            Line("}");
        }
    }
}
