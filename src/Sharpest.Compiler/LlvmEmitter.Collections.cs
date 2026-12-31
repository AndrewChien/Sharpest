namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitCollectionCopy(LirCollectionCopy copy)
    {
        var element = ((SequenceTypeSymbol)copy.Target.Type).ElementType;
        var size = TargetLayout.Get(element).Size;
        if (size == 0) return;
        var source = LoadArrayHeader(Address(copy.Source));
        var length = Register($"extractvalue %sharpest.array {source}, 1");
        var empty = Register($"icmp eq i32 {length}, 0");
        var id = guard++;
        Line($"  br i1 {empty}, label %collection_done{id}, label %collection_copy{id}");
        Line($"collection_copy{id}:");
        var pointer = Register($"extractvalue %sharpest.array {source}, 0");
        var target = LoadArrayHeader(Address(copy.Target));
        var data = Register($"extractvalue %sharpest.array {target}, 0");
        var offset = Register($"zext i32 {Read(copy.Offset)} to i64");
        var destination = Register($"getelementptr {Type(element)}, ptr {data}, i64 {offset}");
        var wide = Register($"zext i32 {length} to i64");
        var bytes = Register($"mul i64 {wide}, {size}");
        // Checked lengths cover every destination, which is fresh and unpublished.
        Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {destination}, ptr {pointer}, i64 {bytes}, i1 false)");
        Line($"  br label %collection_done{id}");
        Line($"collection_done{id}:");
    }
}
