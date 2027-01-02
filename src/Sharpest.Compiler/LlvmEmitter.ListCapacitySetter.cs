namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListSetCapacityHelpers(LirProgram program)
    {
        var used = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirListSetCapacity>().Select(set => (ListTypeSymbol)set.List.Type).Distinct();
        foreach (var list in used)
        {
            var size = TargetLayout.Get(list.ElementType).Size;
            Line($"define internal void @sharpest_list_set_capacity{lists[list]}(ptr noalias nocapture %list, i32 %value) {{");
            Line("entry:");
            Line("  %old = load %sharpest.list, ptr %list");
            Line("  %count = extractvalue %sharpest.list %old, 1");
            Line("  %invalid = icmp slt i32 %value, %count");
            Line("  br i1 %invalid, label %panic, label %check");
            Line("panic:");
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
            Line("check:");
            Line("  %capacity = extractvalue %sharpest.list %old, 2");
            Line("  %same = icmp eq i32 %capacity, %value");
            Line("  br i1 %same, label %done, label %resize");
            Line("resize:");
            if (size == 0)
            {
                Line("  %with_data = insertvalue %sharpest.list %old, ptr @sharpest_zst, 0");
            }
            else
            {
                Line("  %data = extractvalue %sharpest.list %old, 0");
                Line("  %empty = icmp eq i32 %value, 0");
                Line("  br i1 %empty, label %release, label %storage");
                Line("release:");
                Line("  call void @sharpest_drop(ptr %data)");
                Line("  br label %install");
                Line("storage:");
                Line("  %wide = zext i32 %value to i64");
                Line($"  %bytes = mul i64 %wide, {size}");
                Line("  %fresh = icmp eq i32 %capacity, 0");
                Line("  br i1 %fresh, label %allocate, label %relocate");
                Line("allocate:");
                Line("  %initial = call ptr @sharpest_alloc_uninit(i64 %bytes)");
                Line("  br label %install");
                Line("relocate:");
                Line("  %resized = call ptr @sharpest_realloc(ptr %data, i64 %bytes)");
                Line("  br label %install");
                Line("install:");
                Line("  %result_data = phi ptr [ null, %release ], [ %initial, %allocate ], [ %resized, %relocate ]");
                Line("  %with_data = insertvalue %sharpest.list %old, ptr %result_data, 0");
            }
            Line("  %result = insertvalue %sharpest.list %with_data, i32 %value, 2");
            Line("  store %sharpest.list %result, ptr %list");
            Line("  br label %done");
            Line("done:");
            Line("  ret void");
            Line("}");
        }
    }
}
