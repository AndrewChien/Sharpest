namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private readonly Dictionary<string, int> stringData = [];

    private void EmitStringData(LirProgram program)
    {
        Line("%sharpest.string = type { ptr, i32, i32 }");
        foreach (var literal in program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).OfType<LirStringLiteral>())
        {
            if (literal.Utf8.Length == 0) continue;
            var key = Convert.ToHexString(literal.Utf8);
            if (stringData.ContainsKey(key)) continue;
            var id = stringData.Count;
            stringData.Add(key, id);
            var bytes = string.Concat(literal.Utf8.Select(b => $"\\{b:X2}"));
            Line($"@sharpest_text{id} = private unnamed_addr constant [{literal.Utf8.Length} x i8] c\"{bytes}\", align 1");
        }
    }

    private void EmitStringDropHelper()
    {
        Line("define internal void @sharpest_drop_string(ptr %text) {");
        Line("entry:");
        DropString("%text");
        Line("  ret void");
        Line("}");
    }

    private void EmitStringLiteral(LirStringLiteral literal)
    {
        var value = literal.Utf8.Length == 0 ? "zeroinitializer"
            : $"{{ ptr @sharpest_text{stringData[Convert.ToHexString(literal.Utf8)]}, i32 {literal.Utf8.Length}, i32 0 }}";
        Store(literal.Target, value);
    }

    private void EmitStringConcat(LirStringConcat text)
    {
        var left = Register($"load %sharpest.string, ptr {Address(text.Left)}");
        var right = Register($"load %sharpest.string, ptr {Address(text.Right)}");
        var leftData = Register($"extractvalue %sharpest.string {left}, 0");
        var rightData = Register($"extractvalue %sharpest.string {right}, 0");
        var leftLength = Register($"extractvalue %sharpest.string {left}, 1");
        var rightLength = Register($"extractvalue %sharpest.string {right}, 1");
        var leftWide = Register($"zext i32 {leftLength} to i64");
        var rightWide = Register($"zext i32 {rightLength} to i64");
        var total = Register($"add nuw i64 {leftWide}, {rightWide}");
        PanicIf(Register($"icmp ugt i64 {total}, 2147483647"));
        var id = guard++;
        Store(text.Target, "zeroinitializer");
        var empty = Register($"icmp eq i64 {total}, 0");
        Line($"  br i1 {empty}, label %concat_done{id}, label %concat_alloc{id}");
        Line($"concat_alloc{id}:");
        var data = Register($"call ptr @sharpest_alloc_uninit(i64 {total})");
        Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {data}, ptr {leftData}, i64 {leftWide}, i1 false)");
        var suffix = Register($"getelementptr i8, ptr {data}, i64 {leftWide}");
        Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {suffix}, ptr {rightData}, i64 {rightWide}, i1 false)");
        var length = Register($"trunc i64 {total} to i32");
        var pointer = Register($"insertvalue %sharpest.string zeroinitializer, ptr {data}, 0");
        var size = Register($"insertvalue %sharpest.string {pointer}, i32 {length}, 1");
        var value = Register($"insertvalue %sharpest.string {size}, i32 {length}, 2");
        Store(text.Target, value);
        Line($"  br label %concat_done{id}");
        Line($"concat_done{id}:");
    }

    private void EmitStringFromUtf8(LirStringFromUtf8 text)
    {
        var input = Read(text.Bytes);
        var data = Register($"extractvalue %sharpest.array {input}, 0");
        var length = Register($"extractvalue %sharpest.array {input}, 1");
        var valid = Register($"call i1 @s{text.Validator.Id}(%sharpest.array {input}, ptr %text_count{text.Target.Id}, ptr %text_error_slot{text.Target.Id})");
        Clear(text.Bytes.Slot!);
        Store(text.Target, "zeroinitializer");
        var type = (VariantTypeSymbol)text.Target.Type;
        var id = guard++;
        Line($"  br i1 {valid}, label %text_ok{id}, label %text_error{id}");
        Line($"text_ok{id}:");
        var pointer = Register($"insertvalue %sharpest.string zeroinitializer, ptr {data}, 0");
        var size = Register($"insertvalue %sharpest.string {pointer}, i32 {length}, 1");
        var value = Register($"insertvalue %sharpest.string {size}, i32 {length}, 2");
        StoreAt(TypeSymbol.String, VariantPayload(type, $"%v{text.Target.Id}", 1), value);
        Line($"  store i8 1, ptr %v{text.Target.Id}");
        Line($"  br label %text_done{id}");
        Line($"text_error{id}:");
        Line($"  call void @sharpest_drop(ptr {data})");
        var error = Register($"load i32, ptr %text_error_slot{text.Target.Id}");
        StoreAt(TypeSymbol.Int, VariantPayload(type, $"%v{text.Target.Id}", 2), error);
        Line($"  store i8 2, ptr %v{text.Target.Id}");
        Line($"  br label %text_done{id}");
        Line($"text_done{id}:");
    }

    private void DropString(string address)
    {
        var value = Register($"load %sharpest.string, ptr {address}");
        var capacity = Register($"extractvalue %sharpest.string {value}, 2");
        var owns = Register($"icmp ne i32 {capacity}, 0");
        var id = guard++;
        Line($"  br i1 {owns}, label %text_drop{id}, label %text_dropped{id}");
        Line($"text_drop{id}:");
        var data = Register($"extractvalue %sharpest.string {value}, 0");
        Line($"  call void @sharpest_drop(ptr {data})");
        Line($"  br label %text_dropped{id}");
        Line($"text_dropped{id}:");
    }
}
