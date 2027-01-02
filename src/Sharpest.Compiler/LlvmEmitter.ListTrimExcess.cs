namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListTrimExcessHelpers(LirProgram program)
    {
        var used = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirListTrimExcess>().Select(trim => (ListTypeSymbol)trim.List.Type).Distinct();
        foreach (var list in used)
        {
            var size = TargetLayout.Get(list.ElementType).Size;
            Line($"define internal void @sharpest_list_trim{lists[list]}(ptr noalias nocapture %list) {{");
            Line("entry:");
            Line("  %old = load %sharpest.list, ptr %list");
            Line("  %count = extractvalue %sharpest.list %old, 1");
            Line("  %capacity = extractvalue %sharpest.list %old, 2");
            // Widen before multiplying; the threshold remains exact up to int.MaxValue.
            Line("  %wide_capacity = zext i32 %capacity to i64");
            Line("  %nine = mul i64 %wide_capacity, 9");
            Line("  %threshold_wide = udiv i64 %nine, 10");
            Line("  %threshold = trunc i64 %threshold_wide to i32");
            Line("  %trim = icmp ult i32 %count, %threshold");
            Line("  br i1 %trim, label %shrink, label %done");
            Line("shrink:");
            if (size == 0)
            {
                Line("  %resized = insertvalue %sharpest.list %old, i32 %count, 2");
                Line("  store %sharpest.list %resized, ptr %list");
            }
            else
            {
                Line("  %data = extractvalue %sharpest.list %old, 0");
                Line("  %empty = icmp eq i32 %count, 0");
                Line("  br i1 %empty, label %release, label %relocate");
                Line("release:");
                Line("  call void @sharpest_drop(ptr %data)");
                Line("  br label %install");
                Line("relocate:");
                Line("  %wide_count = zext i32 %count to i64");
                Line($"  %bytes = mul i64 %wide_count, {size}");
                Line("  %allocation = call ptr @sharpest_realloc(ptr %data, i64 %bytes)");
                Line("  br label %install");
                Line("install:");
                Line("  %result_data = phi ptr [ null, %release ], [ %allocation, %relocate ]");
                Line("  %with_data = insertvalue %sharpest.list %old, ptr %result_data, 0");
                Line("  %resized = insertvalue %sharpest.list %with_data, i32 %count, 2");
                Line("  store %sharpest.list %resized, ptr %list");
            }
            Line("  br label %done");
            Line("done:");
            Line("  ret void");
            Line("}");
        }
    }
}
