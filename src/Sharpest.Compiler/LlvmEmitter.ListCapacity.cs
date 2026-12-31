namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListEnsureCapacityHelpers(LirProgram program)
    {
        var used = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirListEnsureCapacity>().Select(r => (ListTypeSymbol)r.List.Type)
            .Concat(program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
                .OfType<LirListAddRange>().Select(r => (ListTypeSymbol)r.List.Type))
            .Concat(program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
                .OfType<LirListInsertRange>().Select(r => (ListTypeSymbol)r.List.Type)).Distinct();
        foreach (var list in used)
        {
            var size = TargetLayout.Get(list.ElementType).Size;
            Line($"define internal i32 @sharpest_list_reserve{lists[list]}(ptr noalias nocapture %list, i32 %minimum) {{");
            Line("entry:");
            Line("  %negative = icmp slt i32 %minimum, 0");
            Line("  br i1 %negative, label %panic, label %check");
            Line("panic:");
            Line("  call void @ExitProcess(i32 70)");
            Line("  unreachable");
            Line("check:");
            Line("  %old = load %sharpest.list, ptr %list");
            Line("  %data = extractvalue %sharpest.list %old, 0");
            Line("  %capacity = extractvalue %sharpest.list %old, 2");
            Line("  %enough = icmp sge i32 %capacity, %minimum");
            Line("  br i1 %enough, label %done, label %grow");
            Line("grow:");
            Line("  %zero = icmp eq i32 %capacity, 0");
            Line("  %large = icmp sgt i32 %capacity, 1073741823");
            Line("  %double = shl i32 %capacity, 1");
            Line("  %bounded = select i1 %large, i32 2147483647, i32 %double");
            Line("  %growth = select i1 %zero, i32 4, i32 %bounded");
            Line("  %too_small = icmp slt i32 %growth, %minimum");
            Line("  %new_capacity = select i1 %too_small, i32 %minimum, i32 %growth");
            Line("  %wide = zext i32 %new_capacity to i64");
            Line($"  %bytes = mul i64 %wide, {size}");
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
            Line("  br label %done");
            Line("done:");
            Line("  %result = phi i32 [ %capacity, %check ], [ %new_capacity, %install ]");
            Line("  ret i32 %result");
            Line("}");
        }
    }
}
