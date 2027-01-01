namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitIndexOfAny(LirIndexOfAny search)
    {
        if (search.Equality is not null)
        {
            EmitEquatableSearch(search);
            return;
        }
        var element = ((SpanTypeSymbol)search.Source.Type).ElementType;
        var storage = element == TypeSymbol.Bool ? "i8" : Type(element);
        var handle = Register($"load %sharpest.array, ptr {Address(search.Source)}");
        var pointer = Register($"extractvalue %sharpest.array {handle}, 0");
        var length = Register($"extractvalue %sharpest.array {handle}, 1");
        var first = Read(search.First);
        var second = Read(search.Second);
        if (element == TypeSymbol.Bool)
        {
            first = Register($"zext i1 {first} to i8");
            second = Register($"zext i1 {second} to i8");
        }
        var third = search.Third is { } value ? Read(value) : null;
        if (third is not null && element == TypeSymbol.Bool) third = Register($"zext i1 {third} to i8");
        var extra = third is null ? "" : $", {storage} {third}";
        var helper = search.Reverse ? $"sharpest_last_index_of{(search.Single ? "" : third is null ? "_any" : "_any3")}_{storage}"
            : $"sharpest_index_of_any{(third is null ? "" : "3")}_{storage}";
        var needles = search.Reverse && search.Single ? "" : $", {storage} {second}{extra}";
        Store(search.Target, Register($"call i32 @{helper}(ptr {pointer}, i32 {length}, {storage} {first}{needles})"));
    }

    private void EmitIndexOfAnyHelpers(LirProgram program)
    {
        EmitLastIndexOfHelpers(program);
        var searches = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        var types = searches.OfType<LirIndexOfAny>().Where(search => search.Equality is null && !search.Reverse)
            .Select(s => (Type: ((SpanTypeSymbol)s.Source.Type).ElementType, Count: s.Third is null ? 2 : 3, Reverse: false))
            .Concat(searches.OfType<LirIndexOfAnyValues>().Where(search => search.Equality is null)
                .Select(s => (Type: ((SpanTypeSymbol)s.Source.Type).ElementType, Count: 0, s.Reverse)))
            .Select(s => (Scalar: s.Type == TypeSymbol.Bool ? "i8" : Type(s.Type), Width: checked((int)TargetLayout.Get(s.Type).Size * 8), s.Count, s.Reverse))
            .Distinct().OrderBy(type => type.Width).ThenBy(type => type.Scalar).ThenBy(type => type.Count).ThenBy(type => type.Reverse).ToArray();
        if (types.Length == 0) return;
        foreach (var (scalar, width, count, reverse) in types)
        {
            if (count == 0) { EmitIndexOfAnyValuesHelper(scalar, width, reverse); continue; }
            var lanes = 128 / width;
            var floating = scalar is "float" or "double";
            var vector = $"<{lanes} x {scalar}>";
            var extra = count == 3 ? $", {scalar} %third" : "";
            Line($"define internal i32 @sharpest_index_of_any{(count == 3 ? "3" : "")}_{scalar}(ptr nocapture readonly %data, i32 %length, {scalar} %first, {scalar} %second{extra}) alwaysinline nounwind willreturn memory(argmem: read) {{");
            Line("entry:");
            Line("  %size = zext i32 %length to i64");
            Line($"  %first_lane = insertelement {vector} poison, {scalar} %first, i32 0");
            Line($"  %firsts = shufflevector {vector} %first_lane, {vector} poison, <{lanes} x i32> zeroinitializer");
            Line($"  %second_lane = insertelement {vector} poison, {scalar} %second, i32 0");
            Line($"  %seconds = shufflevector {vector} %second_lane, {vector} poison, <{lanes} x i32> zeroinitializer");
            if (count == 3)
            {
                Line($"  %third_lane = insertelement {vector} poison, {scalar} %third, i32 0");
                Line($"  %thirds = shufflevector {vector} %third_lane, {vector} poison, <{lanes} x i32> zeroinitializer");
            }
            Line("  br label %chunks");
            Line("chunks:");
            Line("  %index = phi i64 [ 0, %entry ], [ %next, %advance ]");
            Line("  %remaining = sub i64 %size, %index");
            Line($"  %full = icmp uge i64 %remaining, {lanes}");
            Line("  br i1 %full, label %compare, label %tail");
            Line("compare:");
            Line($"  %chunk = getelementptr {scalar}, ptr %data, i64 %index");
            // No vector load crosses the logical view boundary; no vector alignment is assumed.
            Line($"  %items = load {vector}, ptr %chunk, align 1");
            if (floating)
            {
                EmitFloatingValueEquality("eq_first", vector, $"<{lanes} x i1>", "%items", "%firsts");
                EmitFloatingValueEquality("eq_second", vector, $"<{lanes} x i1>", "%items", "%seconds");
            }
            else
            {
                Line($"  %eq_first = icmp eq {vector} %items, %firsts");
                Line($"  %eq_second = icmp eq {vector} %items, %seconds");
            }
            if (count == 3)
            {
                if (floating) EmitFloatingValueEquality("eq_third", vector, $"<{lanes} x i1>", "%items", "%thirds");
                else Line($"  %eq_third = icmp eq {vector} %items, %thirds");
                Line($"  %first_two = or <{lanes} x i1> %eq_first, %eq_second");
                Line($"  %matches = or <{lanes} x i1> %first_two, %eq_third");
            }
            else Line($"  %matches = or <{lanes} x i1> %eq_first, %eq_second");
            EmitSearchMask(width, lanes);
            Line("  %hit = icmp ne i32 %mask, 0");
            Line("  br i1 %hit, label %found_chunk, label %advance");
            Line("found_chunk:");
            Line("  %bit = call i32 @llvm.cttz.i32(i32 %mask, i1 true)");
            if (width == 16) Line("  %lane = lshr i32 %bit, 1");
            Line("  %base = trunc i64 %index to i32");
            Line($"  %found = add i32 %base, {(width == 16 ? "%lane" : "%bit")}");
            Line("  ret i32 %found");
            Line("advance:");
            Line($"  %next = add i64 %index, {lanes}");
            Line("  br label %chunks");
            Line("tail:");
            Line("  %cursor = phi i64 [ %index, %chunks ], [ %following, %tail_next ]");
            Line("  %more = icmp ult i64 %cursor, %size");
            Line("  br i1 %more, label %tail_compare, label %missing");
            Line("tail_compare:");
            Line($"  %address = getelementptr {scalar}, ptr %data, i64 %cursor");
            Line($"  %item = load {scalar}, ptr %address, align 1");
            if (floating) EmitFloatingValueEquality("is_first", scalar, "i1", "%item", "%first");
            else Line($"  %is_first = icmp eq {scalar} %item, %first");
            Line("  br i1 %is_first, label %found_tail, label %tail_second");
            Line("tail_second:");
            if (floating) EmitFloatingValueEquality("is_second", scalar, "i1", "%item", "%second");
            else Line($"  %is_second = icmp eq {scalar} %item, %second");
            Line($"  br i1 %is_second, label %found_tail, label %{(count == 3 ? "tail_third" : "tail_next")}");
            if (count == 3)
            {
                Line("tail_third:");
                if (floating) EmitFloatingValueEquality("is_third", scalar, "i1", "%item", "%third");
                else Line($"  %is_third = icmp eq {scalar} %item, %third");
                Line("  br i1 %is_third, label %found_tail, label %tail_next");
            }
            Line("found_tail:");
            Line("  %tail_result = trunc i64 %cursor to i32");
            Line("  ret i32 %tail_result");
            Line("tail_next:");
            Line("  %following = add i64 %cursor, 1");
            Line("  br label %tail");
            Line("missing:");
            Line("  ret i32 -1");
            Line("}");
        }
    }

    private void EmitSearchMask(int width, int lanes)
    {
        // Windows x64 is little endian: lane zero becomes the least significant mask bit.
        if (width == 16)
        {
            // Preserve both byte sign bits of each matching UTF-16 lane for PMOVMSKB.
            Line("  %wide = sext <8 x i1> %matches to <8 x i16>");
            Line("  %bytes = bitcast <8 x i16> %wide to <16 x i8>");
            Line("  %byte_matches = icmp slt <16 x i8> %bytes, zeroinitializer");
            Line("  %bits = bitcast <16 x i1> %byte_matches to i16");
            Line("  %mask = zext i16 %bits to i32");
        }
        else
        {
            Line($"  %bits = bitcast <{lanes} x i1> %matches to i{lanes}");
            Line($"  %mask = zext i{lanes} %bits to i32");
        }
    }
}
