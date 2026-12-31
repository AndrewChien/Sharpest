namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitListInsertRange(LirListInsertRange insert)
    {
        var type = (ListTypeSymbol)insert.List.Type;
        var address = Address(insert.List);
        var old = Register($"load %sharpest.list, ptr {address}");
        var count = Register($"extractvalue %sharpest.list {old}, 1");
        var index = Read(insert.Index);
        PanicIf(Register($"icmp ugt i32 {index}, {count}"));
        var source = insert.Source is null ? null : LoadArrayHeader(Address(insert.Source));
        var length = source is null ? count : Register($"extractvalue %sharpest.array {source}, 1");
        var pointer = source is null ? null : Register($"extractvalue %sharpest.array {source}, 0");
        var total = Register($"add i32 {count}, {length}");
        PanicIf(Register($"icmp slt i32 {total}, 0"));
        _ = Register($"call i32 @sharpest_list_reserve{lists[type]}(ptr {address}, i32 {total})");
        var size = TargetLayout.Get(type.ElementType).Size;
        if (size != 0)
        {
            var id = guard++;
            var empty = Register($"icmp eq i32 {length}, 0");
            Line($"  br i1 {empty}, label %insert_range_done{id}, label %insert_range_shift{id}");
            Line($"insert_range_shift{id}:");
            var data = Register($"load ptr, ptr {address}");
            string Offset(string offset) => Register($"getelementptr {Type(type.ElementType)}, ptr {data}, i64 {offset}");
            string Wide(string value) => Register($"zext i32 {value} to i64");
            string Bytes(string value) => Register($"mul i64 {value}, {size}");
            var wideIndex = Wide(index);
            var wideLength = Wide(length);
            var tail = Register($"sub i32 {count}, {index}");
            var wideTail = Wide(tail);
            var destination = Offset(wideIndex);
            var following = Register($"add i64 {wideIndex}, {wideLength}");
            var shifted = Offset(following);
            var noTail = Register($"icmp eq i32 {tail}, 0");
            Line($"  br i1 {noTail}, label %insert_range_copy{id}, label %insert_range_move{id}");
            Line($"insert_range_move{id}:");
            Line($"  call void @llvm.memmove.p0.p0.i64(ptr {shifted}, ptr {destination}, i64 {Bytes(wideTail)}, i1 false)");
            Line($"  br label %insert_range_copy{id}");
            Line($"insert_range_copy{id}:");
            if (pointer is not null)
                Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {destination}, ptr {pointer}, i64 {Bytes(wideLength)}, i1 false)");
            else
            {
                // After shifting, the original prefix remains at [0,index) and
                // the original suffix is at [count+index,2*count). Both copies
                // into the insertion gap are disjoint, including the endpoints.
                var noPrefix = Register($"icmp eq i32 {index}, 0");
                Line($"  br i1 {noPrefix}, label %insert_range_self_tail{id}, label %insert_range_self_prefix{id}");
                Line($"insert_range_self_prefix{id}:");
                Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {destination}, ptr {data}, i64 {Bytes(wideIndex)}, i1 false)");
                Line($"  br label %insert_range_self_tail{id}");
                Line($"insert_range_self_tail{id}:");
                Line($"  br i1 {noTail}, label %insert_range_done{id}, label %insert_range_self_copy{id}");
                Line($"insert_range_self_copy{id}:");
                var split = Register($"add i64 {wideIndex}, {wideIndex}");
                var suffixDestination = Offset(split);
                Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {suffixDestination}, ptr {shifted}, i64 {Bytes(wideTail)}, i1 false)");
            }
            Line($"  br label %insert_range_done{id}");
            Line($"insert_range_done{id}:");
        }
        var countAddress = Register($"getelementptr %sharpest.list, ptr {address}, i32 0, i32 1");
        Line($"  store i32 {total}, ptr {countAddress}");
    }
}
