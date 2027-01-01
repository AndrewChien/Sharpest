namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitIndexOfAny(LirIndexOfAny search)
    {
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
        Store(search.Target, Register($"call i32 @sharpest_index_of_any_{storage}(ptr {pointer}, i32 {length}, {storage} {first}, {storage} {second})"));
    }

    private void EmitIndexOfAnyHelpers(LirProgram program)
    {
        var types = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirIndexOfAny>().Select(s => ((SpanTypeSymbol)s.Source.Type).ElementType)
            .Select(type => (Scalar: type == TypeSymbol.Bool ? "i8" : Type(type), Width: checked((int)TargetLayout.Get(type).Size * 8)))
            .Distinct().OrderBy(type => type.Width).ThenBy(type => type.Scalar).ToArray();
        if (types.Length == 0) return;
        Line("declare i32 @llvm.cttz.i32(i32, i1 immarg)");
        foreach (var (scalar, width) in types)
        {
            var lanes = 128 / width;
            var floating = scalar is "float" or "double";
            var vector = $"<{lanes} x {scalar}>";
            Line($"define internal i32 @sharpest_index_of_any_{scalar}(ptr nocapture readonly %data, i32 %length, {scalar} %first, {scalar} %second) alwaysinline nounwind willreturn memory(argmem: read) {{");
            Line("entry:");
            Line("  %size = zext i32 %length to i64");
            Line($"  %first_lane = insertelement {vector} poison, {scalar} %first, i32 0");
            Line($"  %firsts = shufflevector {vector} %first_lane, {vector} poison, <{lanes} x i32> zeroinitializer");
            Line($"  %second_lane = insertelement {vector} poison, {scalar} %second, i32 0");
            Line($"  %seconds = shufflevector {vector} %second_lane, {vector} poison, <{lanes} x i32> zeroinitializer");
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
            Line($"  %matches = or <{lanes} x i1> %eq_first, %eq_second");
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
            Line("  br i1 %is_second, label %found_tail, label %tail_next");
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
}
