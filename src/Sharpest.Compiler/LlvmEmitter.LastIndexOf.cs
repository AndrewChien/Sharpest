namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitLastIndexOfHelpers(LirProgram program)
    {
        var types = program.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirIndexOfAny>().Where(search => search.Equality is null && search.Reverse)
            .Select(search => ((SpanTypeSymbol)search.Source.Type).ElementType)
            .Select(type => (Scalar: type == TypeSymbol.Bool ? "i8" : Type(type), Width: checked((int)TargetLayout.Get(type).Size * 8)))
            .Distinct().OrderBy(type => type.Width).ThenBy(type => type.Scalar);
        foreach (var (scalar, width) in types)
        {
            var lanes = 128 / width;
            var vector = $"<{lanes} x {scalar}>";
            var floating = scalar is "float" or "double";
            Line($"define internal i32 @sharpest_last_index_of_{scalar}(ptr nocapture readonly %data, i32 %length, {scalar} %needle) alwaysinline nounwind willreturn memory(argmem: read) {{");
            Line("entry:");
            Line("  %size = zext i32 %length to i64");
            Line($"  %lane0 = insertelement {vector} poison, {scalar} %needle, i32 0");
            Line($"  %needles = shufflevector {vector} %lane0, {vector} poison, <{lanes} x i32> zeroinitializer");
            Line("  br label %chunks");
            Line("chunks:");
            Line("  %cursor = phi i64 [ %size, %entry ], [ %base, %advance ]");
            Line($"  %full = icmp uge i64 %cursor, {lanes}");
            Line("  br i1 %full, label %compare, label %tail");
            Line("compare:");
            // Subtract and load only after proving an entire chunk is in the logical view.
            Line($"  %base = sub i64 %cursor, {lanes}");
            Line($"  %chunk = getelementptr {scalar}, ptr %data, i64 %base");
            Line($"  %items = load {vector}, ptr %chunk, align 1");
            if (floating) EmitFloatingValueEquality("matches", vector, $"<{lanes} x i1>", "%items", "%needles");
            else Line($"  %matches = icmp eq {vector} %items, %needles");
            EmitSearchMask(width, lanes);
            Line("  %hit = icmp ne i32 %mask, 0");
            Line("  br i1 %hit, label %found_chunk, label %advance");
            Line("found_chunk:");
            Line("  %leading = call i32 @llvm.ctlz.i32(i32 %mask, i1 true)");
            Line("  %bit = sub i32 31, %leading");
            if (width == 16) Line("  %lane = lshr i32 %bit, 1");
            Line("  %index = trunc i64 %base to i32");
            Line($"  %found = add i32 %index, {(width == 16 ? "%lane" : "%bit")}");
            Line("  ret i32 %found");
            Line("advance:");
            Line("  br label %chunks");
            Line("tail:");
            Line("  %remaining = phi i64 [ %cursor, %chunks ], [ %previous, %tail_next ]");
            Line("  %more = icmp ne i64 %remaining, 0");
            Line("  br i1 %more, label %tail_compare, label %missing");
            Line("tail_compare:");
            Line("  %previous = sub i64 %remaining, 1");
            Line($"  %address = getelementptr {scalar}, ptr %data, i64 %previous");
            Line($"  %item = load {scalar}, ptr %address, align 1");
            if (floating) EmitFloatingValueEquality("same", scalar, "i1", "%item", "%needle");
            else Line($"  %same = icmp eq {scalar} %item, %needle");
            Line("  br i1 %same, label %found_tail, label %tail_next");
            Line("tail_next:");
            Line("  br label %tail");
            Line("found_tail:");
            Line("  %tail_result = trunc i64 %previous to i32");
            Line("  ret i32 %tail_result");
            Line("missing:");
            Line("  ret i32 -1");
            Line("}");
        }
    }
}
