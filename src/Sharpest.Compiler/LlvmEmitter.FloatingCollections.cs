namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    // Default floating value equality: either ordered equal or both NaN.
    private void EmitFloatingValueEquality(string name, string type, string mask, string left, string right)
    {
        Line($"  %{name}_ordered = fcmp oeq {type} {left}, {right}");
        Line($"  %{name}_left_nan = fcmp uno {type} {left}, {left}");
        Line($"  %{name}_right_nan = fcmp uno {type} {right}, {right}");
        Line($"  %{name}_both_nan = and {mask} %{name}_left_nan, %{name}_right_nan");
        Line($"  %{name} = or {mask} %{name}_ordered, %{name}_both_nan");
    }

    private void EmitFloatingSequenceEqualHelpers(LirProgram program)
    {
        var types = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirSequenceEqual>().Select(equal => ((SpanTypeSymbol)equal.Left.Type).ElementType)
            .Where(NumericTypes.IsFloating).Distinct().OrderBy(type => Type(type));
        foreach (var element in types)
        {
            var scalar = Type(element);
            var lanes = 16 / TargetLayout.Get(element).Size;
            var vector = $"<{lanes} x {scalar}>";
            Line($"define internal i1 @sharpest_sequence_equal_{scalar}(ptr nocapture readonly %left, ptr nocapture readonly %right, i32 %length) alwaysinline nounwind willreturn memory(argmem: read) {{");
            Line("entry:");
            Line("  %size = zext i32 %length to i64");
            Line("  br label %chunks");
            Line("chunks:");
            Line("  %index = phi i64 [ 0, %entry ], [ %next, %advance ]");
            Line("  %remaining = sub i64 %size, %index");
            Line($"  %full = icmp uge i64 %remaining, {lanes}");
            Line("  br i1 %full, label %compare, label %tail");
            Line("compare:");
            Line($"  %a = getelementptr {scalar}, ptr %left, i64 %index");
            Line($"  %b = getelementptr {scalar}, ptr %right, i64 %index");
            // Only full, logically readable vectors are loaded; slices need no alignment.
            Line($"  %items_a = load {vector}, ptr %a, align 1");
            Line($"  %items_b = load {vector}, ptr %b, align 1");
            EmitFloatingValueEquality("equal", vector, $"<{lanes} x i1>", "%items_a", "%items_b");
            Line($"  %bits = bitcast <{lanes} x i1> %equal to i{lanes}");
            Line($"  %all = icmp eq i{lanes} %bits, -1");
            Line("  br i1 %all, label %advance, label %different");
            Line("advance:");
            Line($"  %next = add i64 %index, {lanes}");
            Line("  br label %chunks");
            Line("tail:");
            Line("  %cursor = phi i64 [ %index, %chunks ], [ %following, %tail_next ]");
            Line("  %more = icmp ult i64 %cursor, %size");
            Line("  br i1 %more, label %tail_compare, label %same");
            Line("tail_compare:");
            Line($"  %address_a = getelementptr {scalar}, ptr %left, i64 %cursor");
            Line($"  %address_b = getelementptr {scalar}, ptr %right, i64 %cursor");
            Line($"  %item_a = load {scalar}, ptr %address_a, align 1");
            Line($"  %item_b = load {scalar}, ptr %address_b, align 1");
            EmitFloatingValueEquality("tail_equal", scalar, "i1", "%item_a", "%item_b");
            Line("  br i1 %tail_equal, label %tail_next, label %different");
            Line("tail_next:");
            Line("  %following = add i64 %cursor, 1");
            Line("  br label %tail");
            Line("same:");
            Line("  ret i1 true");
            Line("different:");
            Line("  ret i1 false");
            Line("}");
        }
    }
}
