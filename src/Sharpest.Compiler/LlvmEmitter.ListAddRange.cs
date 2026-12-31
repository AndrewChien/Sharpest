namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListAddRange(LirListAddRange add)
    {
        var type = (ListTypeSymbol)add.List.Type;
        var address = Address(add.List);
        var old = Register($"load %sharpest.list, ptr {address}");
        var oldCount = Register($"extractvalue %sharpest.list {old}, 1");
        var source = add.Source is null ? null : LoadArrayHeader(Address(add.Source));
        var length = source is null ? oldCount : Register($"extractvalue %sharpest.array {source}, 1");
        var pointer = source is null ? null : Register($"extractvalue %sharpest.array {source}, 0");
        var total = Register($"add i32 {oldCount}, {length}");
        PanicIf(Register($"icmp slt i32 {total}, 0"));
        _ = Register($"call i32 @sharpest_list_reserve{lists[type]}(ptr {address}, i32 {total})");
        if (TargetLayout.Get(type.ElementType).Size != 0)
        {
            var empty = Register($"icmp eq i32 {length}, 0");
            var id = guard++;
            Line($"  br i1 {empty}, label %add_range_done{id}, label %add_range_copy{id}");
            Line($"add_range_copy{id}:");
            // Re-read storage after reserve; self-appends use the relocated prefix.
            var data = Register($"load ptr, ptr {address}");
            var offset = Register($"zext i32 {oldCount} to i64");
            var destination = Register($"getelementptr {Type(type.ElementType)}, ptr {data}, i64 {offset}");
            var wide = Register($"zext i32 {length} to i64");
            var bytes = Register($"mul i64 {wide}, {TargetLayout.Get(type.ElementType).Size}");
            Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {destination}, ptr {pointer ?? data}, i64 {bytes}, i1 false)");
            Line($"  br label %add_range_done{id}");
            Line($"add_range_done{id}:");
        }
        var countAddress = Register($"getelementptr %sharpest.list, ptr {address}, i32 0, i32 1");
        Line($"  store i32 {total}, ptr {countAddress}");
    }
}
