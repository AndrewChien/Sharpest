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

    private void EmitStringAppendHelper()
    {
        Line("""
            define internal void @sharpest_append_string(ptr nocapture %target, %sharpest.string %suffix) {
            entry:
              %old = load %sharpest.string, ptr %target
              %data = extractvalue %sharpest.string %old, 0
              %length = extractvalue %sharpest.string %old, 1
              %capacity = extractvalue %sharpest.string %old, 2
              %source = extractvalue %sharpest.string %suffix, 0
              %count = extractvalue %sharpest.string %suffix, 1
              %wide_length = zext i32 %length to i64
              %wide_count = zext i32 %count to i64
              %required = add nuw i64 %wide_length, %wide_count
              %overflow = icmp ugt i64 %required, 2147483647
              br i1 %overflow, label %panic, label %check_empty
            check_empty:
              %empty = icmp eq i32 %count, 0
              br i1 %empty, label %done, label %check_capacity
            check_capacity:
              %wide_capacity = zext i32 %capacity to i64
              %fits = icmp ule i64 %required, %wide_capacity
              br i1 %fits, label %append, label %grow
            grow:
              %double = shl nuw i64 %wide_capacity, 1
              %needs_more = icmp ugt i64 %required, %double
              %wanted = select i1 %needs_more, i64 %required, i64 %double
              %small = icmp ult i64 %wanted, 8
              %minimum = select i1 %small, i64 8, i64 %wanted
              %large = icmp ugt i64 %minimum, 2147483647
              %next = select i1 %large, i64 2147483647, i64 %minimum
              %owns = icmp ne i32 %capacity, 0
              %same_source = icmp eq ptr %data, %source
              %self_source = and i1 %owns, %same_source
              br i1 %owns, label %resize, label %allocate
            allocate:
              %fresh = call ptr @sharpest_alloc_uninit(i64 %next)
              call void @llvm.memcpy.p0.p0.i64(ptr %fresh, ptr %data, i64 %wide_length, i1 false)
              br label %install
            resize:
              %grown = call ptr @sharpest_realloc(ptr %data, i64 %next)
              br label %install
            install:
              %allocation = phi ptr [ %fresh, %allocate ], [ %grown, %resize ]
              %safe_source = select i1 %self_source, ptr %allocation, ptr %source
              %new_capacity = trunc i64 %next to i32
              br label %append
            append:
              %storage = phi ptr [ %data, %check_capacity ], [ %allocation, %install ]
              %bytes = phi ptr [ %source, %check_capacity ], [ %safe_source, %install ]
              %final_capacity = phi i32 [ %capacity, %check_capacity ], [ %new_capacity, %install ]
              %end = getelementptr i8, ptr %storage, i64 %wide_length
              call void @llvm.memcpy.p0.p0.i64(ptr %end, ptr %bytes, i64 %wide_count, i1 false)
              %new_length = trunc i64 %required to i32
              %with_data = insertvalue %sharpest.string zeroinitializer, ptr %storage, 0
              %with_length = insertvalue %sharpest.string %with_data, i32 %new_length, 1
              %result = insertvalue %sharpest.string %with_length, i32 %final_capacity, 2
              store %sharpest.string %result, ptr %target
              br label %done
            done:
              ret void
            panic:
              call void @ExitProcess(i32 70)
              unreachable
            }
            """);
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
