namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitEquatableSearch(LirIndexOfAny search)
    {
        var scalar = Type(search.First.Type);
        var handle = Register($"load %sharpest.array, ptr {Address(search.Source)}");
        var pointer = Register($"extractvalue %sharpest.array {handle}, 0");
        var length = Register($"extractvalue %sharpest.array {handle}, 1");
        var needles = search.Single ? new[] { search.First } : search.Third is { } third
            ? [search.First, search.Second, third] : [search.First, search.Second];
        var arguments = string.Concat(needles.Select(needle => $", {scalar} {Read(needle)}"));
        Store(search.Target, Register($"call i32 @sharpest_equatable_search_{search.Equality!.Id}_{needles.Length}{(search.Reverse ? "_reverse" : "")}(ptr {pointer}, i32 {length}{arguments})"));
    }

    private void EmitEquatableHelpers(LirProgram program)
    {
        var operations = program.Functions.SelectMany(function => function.Blocks).SelectMany(block => block.Instructions).ToArray();
        var methods = operations.Select(operation => operation switch
        {
            LirIndexOfAny search => search.Equality,
            LirIndexOfAnyValues search => search.Equality,
            LirSequenceEqual equal => equal.Equality,
            _ => null
        }).OfType<FunctionSymbol>().DistinctBy(method => method.Id).OrderBy(method => method.Id);
        foreach (var method in methods)
        {
            var scalar = Type(method.Parameters[1].Type);
            Line($$"""
                define internal i1 @sharpest_equatable_equals_{{method.Id}}({{scalar}} %left, {{scalar}} %right) alwaysinline nounwind {
                  %receiver = alloca {{scalar}}
                  store {{scalar}} %left, ptr %receiver
                  %same = call i1 @s{{method.Id}}(ptr %receiver, {{scalar}} %right)
                  ret i1 %same
                }
                """);
        }
        foreach (var search in operations.OfType<LirIndexOfAny>().Where(search => search.Equality is not null)
            .DistinctBy(search => (search.Equality!.Id, Count: search.Single ? 1 : search.Third is null ? 2 : 3, search.Reverse)))
            EmitEquatableSearchHelper(search.Equality!, search.Single ? 1 : search.Third is null ? 2 : 3, search.Reverse);
        foreach (var search in operations.OfType<LirIndexOfAnyValues>().Where(search => search.Equality is not null)
            .DistinctBy(search => (search.Equality!.Id, search.Reverse)))
            EmitEquatableSearchHelper(search.Equality!, 0, search.Reverse);
        foreach (var equal in operations.OfType<LirSequenceEqual>().Where(equal => equal.Equality is not null)
            .DistinctBy(equal => equal.Equality!.Id))
        {
            var method = equal.Equality!;
            var scalar = Type(method.Parameters[1].Type);
            Line($$"""
                define internal i1 @sharpest_equatable_sequence_{{method.Id}}(ptr nocapture readonly %left, ptr nocapture readonly %right, i32 %length) nounwind {
                entry:
                  %size = zext i32 %length to i64
                  br label %search
                search:
                  %index = phi i64 [ 0, %entry ], [ %next, %advance ]
                  %more = icmp ult i64 %index, %size
                  br i1 %more, label %compare, label %done
                compare:
                  %left_ptr = getelementptr {{scalar}}, ptr %left, i64 %index
                  %right_ptr = getelementptr {{scalar}}, ptr %right, i64 %index
                  %left_value = load {{scalar}}, ptr %left_ptr, align 1
                  %right_value = load {{scalar}}, ptr %right_ptr, align 1
                  %same = call i1 @sharpest_equatable_equals_{{method.Id}}({{scalar}} %left_value, {{scalar}} %right_value)
                  br i1 %same, label %advance, label %different
                advance:
                  %next = add i64 %index, 1
                  br label %search
                different:
                  ret i1 false
                done:
                  ret i1 true
                }
                """);
        }
    }

    // Count zero denotes a candidate view; other counts are evaluated value arguments.
    private void EmitEquatableSearchHelper(FunctionSymbol method, int count, bool reverse = false)
    {
        var scalar = Type(method.Parameters[1].Type);
        var arguments = count == 0 ? ", ptr nocapture readonly %values, i32 %length_values"
            : string.Concat(Enumerable.Range(0, count).Select(index => $", {scalar} %needle{index}"));
        Line($"define internal i32 @sharpest_equatable_search_{method.Id}_{count}{(reverse ? "_reverse" : "")}(ptr nocapture readonly %data, i32 %length{arguments}) nounwind {{");
        Line("entry:");
        Line("  %size = zext i32 %length to i64");
        if (count == 0)
        {
            Line("  %size_values = zext i32 %length_values to i64");
            Line("  %has_values = icmp ne i32 %length_values, 0");
            Line("  br i1 %has_values, label %search, label %missing");
        }
        else Line("  br label %search");
        Line("search:");
        Line(reverse ? "  %source_cursor = phi i64 [ %size, %entry ], [ %next, %advance ]" : "  %index = phi i64 [ 0, %entry ], [ %next, %advance ]");
        Line(reverse ? "  %more = icmp ne i64 %source_cursor, 0" : "  %more = icmp ult i64 %index, %size");
        Line("  br i1 %more, label %read, label %missing");
        Line("read:");
        if (reverse) Line("  %index = sub i64 %source_cursor, 1");
        Line($"  %address = getelementptr {scalar}, ptr %data, i64 %index");
        Line($"  %item = load {scalar}, ptr %address, align 1");
        if (count == 0)
        {
            Line("  br label %candidate");
            Line("candidate:");
            Line("  %cursor = phi i64 [ 0, %read ], [ %following, %next_candidate ]");
            Line("  %more_values = icmp ult i64 %cursor, %size_values");
            Line("  br i1 %more_values, label %compare, label %advance");
            Line("compare:");
            Line($"  %needle_ptr = getelementptr {scalar}, ptr %values, i64 %cursor");
            Line($"  %needle = load {scalar}, ptr %needle_ptr, align 1");
            Line($"  %same = call i1 @sharpest_equatable_equals_{method.Id}({scalar} %item, {scalar} %needle)");
            Line("  br i1 %same, label %found, label %next_candidate");
            Line("next_candidate:");
            Line("  %following = add i64 %cursor, 1");
            Line("  br label %candidate");
        }
        else
        {
            Line("  br label %compare0");
            for (var index = 0; index < count; index++)
            {
                Line($"compare{index}:");
                Line($"  %same{index} = call i1 @sharpest_equatable_equals_{method.Id}({scalar} %item, {scalar} %needle{index})");
                Line($"  br i1 %same{index}, label %found, label %{(index + 1 == count ? "advance" : "compare" + (index + 1))}");
            }
        }
        Line("advance:");
        Line(reverse ? "  %next = sub i64 %source_cursor, 1" : "  %next = add i64 %index, 1");
        Line("  br label %search");
        Line("found:");
        Line("  %result = trunc i64 %index to i32");
        Line("  ret i32 %result");
        Line("missing:");
        Line("  ret i32 -1");
        Line("}");
    }
}
