namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitLastIndexOfHelpers(LirProgram program)
    {
        var types = program.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions)
            .OfType<LirIndexOfAny>().Where(search => search.Equality is null && search.Reverse)
            .Select(search => (Type: ((SpanTypeSymbol)search.Source.Type).ElementType, Count: search.Single ? 1 : search.Third is null ? 2 : 3))
            .Select(search => (Scalar: search.Type == TypeSymbol.Bool ? "i8" : Type(search.Type), Width: checked((int)TargetLayout.Get(search.Type).Size * 8), search.Count))
            .Distinct().OrderBy(type => type.Width).ThenBy(type => type.Scalar).ThenBy(type => type.Count);
        foreach (var (scalar, width, count) in types)
        {
            var lanes = 128 / width;
            var vector = $"<{lanes} x {scalar}>";
            var floating = scalar is "float" or "double";
            var name = $"sharpest_last_index_of{(count == 1 ? "" : count == 2 ? "_any" : "_any3")}_{scalar}";
            var arguments = string.Concat(Enumerable.Range(0, count).Select(index => $", {scalar} %needle{index}"));
            Line($"define internal i32 @{name}(ptr nocapture readonly %data, i32 %length{arguments}) alwaysinline nounwind willreturn memory(argmem: read) {{");
            Line("entry:");
            Line("  %size = zext i32 %length to i64");
            for (var index = 0; index < count; index++)
            {
                Line($"  %lane{index} = insertelement {vector} poison, {scalar} %needle{index}, i32 0");
                Line($"  %needles{index} = shufflevector {vector} %lane{index}, {vector} poison, <{lanes} x i32> zeroinitializer");
            }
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
            for (var index = 0; index < count; index++)
            {
                var match = count == 1 ? "matches" : $"match{index}";
                if (floating) EmitFloatingValueEquality(match, vector, $"<{lanes} x i1>", "%items", $"%needles{index}");
                else Line($"  %{match} = icmp eq {vector} %items, %needles{index}");
            }
            if (count == 2) Line($"  %matches = or <{lanes} x i1> %match0, %match1");
            else if (count == 3)
            {
                Line($"  %first_two = or <{lanes} x i1> %match0, %match1");
                Line($"  %matches = or <{lanes} x i1> %first_two, %match2");
            }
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
            for (var index = 0; index < count; index++)
            {
                if (index != 0) Line($"tail_candidate{index}:");
                if (floating) EmitFloatingValueEquality($"same{index}", scalar, "i1", "%item", $"%needle{index}");
                else Line($"  %same{index} = icmp eq {scalar} %item, %needle{index}");
                Line($"  br i1 %same{index}, label %found_tail, label %{(index + 1 == count ? "tail_next" : "tail_candidate" + (index + 1))}");
            }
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
