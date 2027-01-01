namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitIndexOfAnyValues(LirIndexOfAnyValues search)
    {
        var element = ((SpanTypeSymbol)search.Source.Type).ElementType;
        var scalar = element == TypeSymbol.Bool ? "i8" : Type(element);
        var source = Register($"load %sharpest.array, ptr {Address(search.Source)}");
        var data = Register($"extractvalue %sharpest.array {source}, 0");
        var length = Register($"extractvalue %sharpest.array {source}, 1");
        var values = Register($"load %sharpest.array, ptr {Address(search.Values)}");
        var needles = Register($"extractvalue %sharpest.array {values}, 0");
        var count = Register($"extractvalue %sharpest.array {values}, 1");
        var name = search.Equality is { } equality ? $"sharpest_equatable_search_{equality.Id}_0{(search.Reverse ? "_reverse" : "")}"
            : $"sharpest_{(search.Reverse ? "last_index" : "index")}_of_any_values_{scalar}";
        Store(search.Target, Register($"call i32 @{name}(ptr {data}, i32 {length}, ptr {needles}, i32 {count})"));
    }

    private void EmitIndexOfAnyValuesHelper(string scalar, int width, bool reverse)
    {
        var lanes = 128 / width;
        var vector = $"<{lanes} x {scalar}>";
        var mask = $"<{lanes} x i1>";
        var floating = scalar is "float" or "double";
        Line($"define internal i32 @sharpest_{(reverse ? "last_index" : "index")}_of_any_values_{scalar}(ptr nocapture readonly %data, i32 %length, ptr nocapture readonly %values, i32 %count) alwaysinline nounwind willreturn memory(argmem: read) {{");
        Line("entry:");
        Line("  %empty = icmp eq i32 %count, 0");
        Line("  %size = zext i32 %length to i64");
        Line("  %needles = zext i32 %count to i64");
        Line("  br i1 %empty, label %missing, label %chunks");
        Line("chunks:");
        if (reverse)
        {
            Line("  %end = phi i64 [ %size, %entry ], [ %next, %advance ]");
            Line($"  %full = icmp uge i64 %end, {lanes}");
        }
        else
        {
            Line("  %index = phi i64 [ 0, %entry ], [ %next, %advance ]");
            Line("  %remaining = sub i64 %size, %index");
            Line($"  %full = icmp uge i64 %remaining, {lanes}");
        }
        Line("  br i1 %full, label %load_chunk, label %tail");
        Line("load_chunk:");
        if (reverse) Line($"  %index = sub i64 %end, {lanes}");
        Line($"  %chunk = getelementptr {scalar}, ptr %data, i64 %index");
        Line($"  %items = load {vector}, ptr %chunk, align 1");
        Line("  br label %compare");
        Line("compare:");
        Line("  %needle = phi i64 [ 0, %load_chunk ], [ %following_needle, %compare ]");
        Line($"  %accumulated = phi {mask} [ zeroinitializer, %load_chunk ], [ %matches, %compare ]");
        Line($"  %needle_address = getelementptr {scalar}, ptr %values, i64 %needle");
        Line($"  %value = load {scalar}, ptr %needle_address, align 1");
        Line($"  %value_lane = insertelement {vector} poison, {scalar} %value, i32 0");
        Line($"  %broadcast = shufflevector {vector} %value_lane, {vector} poison, <{lanes} x i32> zeroinitializer");
        if (floating) EmitFloatingValueEquality("equal", vector, mask, "%items", "%broadcast");
        else Line($"  %equal = icmp eq {vector} %items, %broadcast");
        // Combine all candidates before choosing the first/last matching source lane.
        Line($"  %matches = or {mask} %accumulated, %equal");
        Line("  %following_needle = add i64 %needle, 1");
        Line("  %more_needles = icmp ult i64 %following_needle, %needles");
        Line("  br i1 %more_needles, label %compare, label %test_chunk");
        Line("test_chunk:");
        EmitSearchMask(width, lanes);
        Line("  %hit = icmp ne i32 %mask, 0");
        Line("  br i1 %hit, label %found_chunk, label %advance");
        Line("found_chunk:");
        if (reverse)
        {
            Line("  %leading = call i32 @llvm.ctlz.i32(i32 %mask, i1 true)");
            Line("  %bit = sub i32 31, %leading");
        }
        else Line("  %bit = call i32 @llvm.cttz.i32(i32 %mask, i1 true)");
        if (width == 16) Line("  %lane = lshr i32 %bit, 1");
        Line("  %base = trunc i64 %index to i32");
        Line($"  %found = add i32 %base, {(width == 16 ? "%lane" : "%bit")}");
        Line("  ret i32 %found");
        Line("advance:");
        Line(reverse ? $"  %next = sub i64 %end, {lanes}" : $"  %next = add i64 %index, {lanes}");
        Line("  br label %chunks");
        Line("tail:");
        Line($"  %cursor = phi i64 [ {(reverse ? "%end" : "%index")}, %chunks ], [ %following, %tail_next ]");
        Line(reverse ? "  %more = icmp ne i64 %cursor, 0" : "  %more = icmp ult i64 %cursor, %size");
        Line("  br i1 %more, label %load_item, label %missing");
        Line("load_item:");
        if (reverse) Line("  %tail_index = sub i64 %cursor, 1");
        Line($"  %address = getelementptr {scalar}, ptr %data, i64 {(reverse ? "%tail_index" : "%cursor")}");
        Line($"  %item = load {scalar}, ptr %address, align 1");
        Line("  br label %tail_compare");
        Line("tail_compare:");
        Line("  %tail_needle = phi i64 [ 0, %load_item ], [ %next_needle, %tail_advance ]");
        Line($"  %tail_address = getelementptr {scalar}, ptr %values, i64 %tail_needle");
        Line($"  %tail_value = load {scalar}, ptr %tail_address, align 1");
        if (floating) EmitFloatingValueEquality("tail_equal", scalar, "i1", "%item", "%tail_value");
        else Line($"  %tail_equal = icmp eq {scalar} %item, %tail_value");
        Line("  br i1 %tail_equal, label %found_tail, label %tail_advance");
        Line("tail_advance:");
        Line("  %next_needle = add i64 %tail_needle, 1");
        Line("  %tail_more = icmp ult i64 %next_needle, %needles");
        Line("  br i1 %tail_more, label %tail_compare, label %tail_next");
        Line("found_tail:");
        Line($"  %tail_result = trunc i64 {(reverse ? "%tail_index" : "%cursor")} to i32");
        Line("  ret i32 %tail_result");
        Line("tail_next:");
        Line(reverse ? "  %following = sub i64 %cursor, 1" : "  %following = add i64 %cursor, 1");
        Line("  br label %tail");
        Line("missing:");
        Line("  ret i32 -1");
        Line("}");
    }
}
