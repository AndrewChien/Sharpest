namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListClearHelpers(LirProgram program)
    {
        var used = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirListClear>().Select(c => (ListTypeSymbol)c.List.Type).Distinct();
        foreach (var list in used)
        {
            Line($"define internal void @sharpest_list_clear{lists[list]}(ptr noalias nocapture %list) {{");
            Line("entry:");
            Line("  %length_slot = getelementptr %sharpest.list, ptr %list, i32 0, i32 1");
            if (!list.ElementType.IsCopy)
            {
                Line("  %count = load i32, ptr %length_slot");
                Line("  %data = load ptr, ptr %list");
            }
            Line("  store i32 0, ptr %length_slot");
            if (!list.ElementType.IsCopy)
            {
                Line("  br label %check");
                Line("check:");
                Line("  %index = phi i32 [ 0, %entry ], [ %next, %element ]");
                Line("  %more = icmp ult i32 %index, %count");
                Line("  br i1 %more, label %element, label %done");
                Line("element:");
                Line("  %offset = zext i32 %index to i64");
                Line($"  %slot = getelementptr {Type(list.ElementType)}, ptr %data, i64 %offset");
                DropAt(list.ElementType, "%slot");
                Line("  %next = add nuw nsw i32 %index, 1");
                Line("  br label %check");
                Line("done:");
            }
            Line("  ret void");
            Line("}");
        }
    }
}
