namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private static string SortStorage(TypeSymbol element) => element == TypeSymbol.Bool ? "i8" : Type(element);
    private static string SortKind(TypeSymbol element, bool custom = false, FunctionSymbol? compare = null, FunctionSymbol? comparable = null) => comparable is not null
        ? "comparable_" + comparable.Id : compare is not null
        ? "comparer_" + compare.Id : custom
        ? "comparison_" + (element == TypeSymbol.Bool ? "bool" : Type(element).TrimStart('%').Replace('.', '_')) : SortStorage(element) +
        (NumericTypes.IsFloating(element) ? "" : IntegerTypes.IsSigned(IntegerTypes.Storage(element)) ? "_s" : "_u");

    private void EmitSort(LirSpanSort sort)
    {
        var element = ((SpanTypeSymbol)sort.TargetView.Type).ElementType;
        var view = Register($"load %sharpest.array, ptr {Address(sort.TargetView)}");
        var data = Register($"extractvalue %sharpest.array {view}, 0");
        var length = Register($"extractvalue %sharpest.array {view}, 1");
        var comparison = sort.Comparison is { } value ? $", {(sort.Compare is null ? "ptr" : Type(value.Type))} {Read(value)}" : "";
        Line($"  call void @sharpest_sort_{SortKind(element, sort.Comparison is not null, sort.Compare, sort.Comparable)}(ptr {data}, i32 {length}{comparison})");
    }

    private void EmitSortHelpers(LirProgram program)
    {
        var elements = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirSpanSort>().Select(s => (Element: ((SpanTypeSymbol)s.TargetView.Type).ElementType, Custom: s.Comparison is not null, Comparer: s.Comparison?.Type, s.Compare, s.Comparable))
            .DistinctBy(s => SortKind(s.Element, s.Custom, s.Compare, s.Comparable)).OrderBy(s => SortKind(s.Element, s.Custom, s.Compare, s.Comparable));
        foreach (var (element, custom, comparer, compare, comparable) in elements)
        {
            var scalar = SortStorage(element);
            var name = "sharpest_sort_" + SortKind(element, custom, compare, comparable);
            var userComparison = custom || comparable is not null;
            var context = custom ? ", ptr %comparison" : "";
            var rootContext = compare is null ? context : $", {Type(comparer!)} %comparer_value";
            var rootState = compare is null ? "" : $$"""
                  %comparison = alloca {{Type(comparer!)}}
                  store {{Type(comparer!)}} %comparer_value, ptr %comparison
                """;
            // A user callback can allocate, perform I/O, or panic; do not promise argmem-only effects.
            var attributes = userComparison ? "nounwind" : "nounwind memory(argmem: readwrite)";
            var aggregate = scalar.StartsWith('%');
            var largerValue = aggregate ? $$"""
                  %larger_ptr = select i1 %right_larger, ptr %right_ptr, ptr %left_ptr
                  %larger_value = load {{scalar}}, ptr %larger_ptr, align 1
                """ : $"  %larger_value = select i1 %right_larger, {scalar} %right_value, {scalar} %left_value";
            var median = aggregate ? $$"""
                  %lower_ptr = select i1 %ordered, ptr %data, ptr %middle_ptr
                  %upper_ptr = select i1 %ordered, ptr %middle_ptr, ptr %data
                  %lower = load {{scalar}}, ptr %lower_ptr, align 1
                  %upper = load {{scalar}}, ptr %upper_ptr, align 1
                  %upper_less = call i1 @{{name}}_less({{scalar}} %upper, {{scalar}} %last_value{{context}})
                  %lower_less = call i1 @{{name}}_less({{scalar}} %lower, {{scalar}} %last_value{{context}})
                  %candidate_ptr = select i1 %lower_less, ptr %last_ptr, ptr %lower_ptr
                  %pivot_ptr = select i1 %upper_less, ptr %upper_ptr, ptr %candidate_ptr
                  %pivot = load {{scalar}}, ptr %pivot_ptr, align 1
                """ : $$"""
                  %lower = select i1 %ordered, {{scalar}} %first_value, {{scalar}} %middle_value
                  %upper = select i1 %ordered, {{scalar}} %middle_value, {{scalar}} %first_value
                  %upper_less = call i1 @{{name}}_less({{scalar}} %upper, {{scalar}} %last_value{{context}})
                  %lower_less = call i1 @{{name}}_less({{scalar}} %lower, {{scalar}} %last_value{{context}})
                  %candidate = select i1 %lower_less, {{scalar}} %last_value, {{scalar}} %lower
                  %pivot = select i1 %upper_less, {{scalar}} %upper, {{scalar}} %candidate
                """;
            Line($"define internal i1 @{name}_less({scalar} %left, {scalar} %right{context}) alwaysinline nounwind{(userComparison ? "" : " memory(none)")} {{");
            if (comparable is not null)
            {
                Line($"  %receiver = alloca {scalar}");
                Line($"  store {scalar} %left, ptr %receiver");
                Line($"  %order = call i32 @s{comparable.Id}(ptr %receiver, {Type(element)} %right)");
                Line("  %less = icmp slt i32 %order, 0");
            }
            else if (custom)
            {
                var left = "%left";
                var right = "%right";
                if (element == TypeSymbol.Bool)
                {
                    Line("  %left_bool = trunc i8 %left to i1");
                    Line("  %right_bool = trunc i8 %right to i1");
                    left = "%left_bool"; right = "%right_bool";
                }
                var target = compare is null ? "%comparison" : $"@s{compare.Id}";
                var receiver = compare is null ? "" : "ptr %comparison, ";
                Line($"  %order = call i32 {target}({receiver}{Type(element)} {left}, {Type(element)} {right})");
                Line("  %less = icmp slt i32 %order, 0");
            }
            else if (NumericTypes.IsFloating(element))
            {
                Line($"  %ordered = fcmp olt {scalar} %left, %right");
                Line($"  %left_nan = fcmp uno {scalar} %left, %left");
                Line($"  %right_number = fcmp ord {scalar} %right, %right");
                Line("  %nan_first = and i1 %left_nan, %right_number");
                Line("  %less = or i1 %ordered, %nan_first");
            }
            else Line($"  %less = icmp {(IntegerTypes.IsSigned(IntegerTypes.Storage(element)) ? "s" : "u")}lt {scalar} %left, %right");
            Line("  ret i1 %less");
            Line("}");
            Line($$"""
                define internal void @{{name}}_insertion(ptr nocapture %data, i64 %count{{context}}) {{attributes}} {
                entry:
                  br label %outer
                outer:
                  %index = phi i64 [ 1, %entry ], [ %next, %store ]
                  %more = icmp ult i64 %index, %count
                  br i1 %more, label %read, label %done
                read:
                  %address = getelementptr {{scalar}}, ptr %data, i64 %index
                  %value = load {{scalar}}, ptr %address, align 1
                  br label %inner
                inner:
                  %position = phi i64 [ %index, %read ], [ %previous, %shift ]
                  %has_previous = icmp ugt i64 %position, 0
                  br i1 %has_previous, label %compare, label %store
                compare:
                  %previous = sub i64 %position, 1
                  %previous_ptr = getelementptr {{scalar}}, ptr %data, i64 %previous
                  %item = load {{scalar}}, ptr %previous_ptr, align 1
                  %less = call i1 @{{name}}_less({{scalar}} %value, {{scalar}} %item{{context}})
                  br i1 %less, label %shift, label %store
                shift:
                  %hole = getelementptr {{scalar}}, ptr %data, i64 %position
                  store {{scalar}} %item, ptr %hole, align 1
                  br label %inner
                store:
                  %destination = getelementptr {{scalar}}, ptr %data, i64 %position
                  store {{scalar}} %value, ptr %destination, align 1
                  %next = add i64 %index, 1
                  br label %outer
                done:
                  ret void
                }
                define internal void @{{name}}_sift(ptr nocapture %data, i64 %start, i64 %count{{context}}) {{attributes}} {
                entry:
                  %start_ptr = getelementptr {{scalar}}, ptr %data, i64 %start
                  %value = load {{scalar}}, ptr %start_ptr, align 1
                  %half = lshr i64 %count, 1
                  br label %loop
                loop:
                  %root = phi i64 [ %start, %entry ], [ %child, %move ]
                  %has_child = icmp ult i64 %root, %half
                  br i1 %has_child, label %children, label %store
                children:
                  %twice = shl i64 %root, 1
                  %left = add i64 %twice, 1
                  %right = add i64 %left, 1
                  %left_ptr = getelementptr {{scalar}}, ptr %data, i64 %left
                  %left_value = load {{scalar}}, ptr %left_ptr, align 1
                  %has_right = icmp ult i64 %right, %count
                  br i1 %has_right, label %compare_children, label %choose
                compare_children:
                  %right_ptr = getelementptr {{scalar}}, ptr %data, i64 %right
                  %right_value = load {{scalar}}, ptr %right_ptr, align 1
                  %right_larger = call i1 @{{name}}_less({{scalar}} %left_value, {{scalar}} %right_value{{context}})
                  %larger = select i1 %right_larger, i64 %right, i64 %left
                {{largerValue}}
                  br label %choose
                choose:
                  %child = phi i64 [ %left, %children ], [ %larger, %compare_children ]
                  %child_value = phi {{scalar}} [ %left_value, %children ], [ %larger_value, %compare_children ]
                  %descend = call i1 @{{name}}_less({{scalar}} %value, {{scalar}} %child_value{{context}})
                  br i1 %descend, label %move, label %store
                move:
                  %hole = getelementptr {{scalar}}, ptr %data, i64 %root
                  store {{scalar}} %child_value, ptr %hole, align 1
                  br label %loop
                store:
                  %destination = getelementptr {{scalar}}, ptr %data, i64 %root
                  store {{scalar}} %value, ptr %destination, align 1
                  ret void
                }
                define internal void @{{name}}_heap(ptr nocapture %data, i64 %count{{context}}) {{attributes}} {
                entry:
                  %half = lshr i64 %count, 1
                  br label %build
                build:
                  %parent = phi i64 [ %half, %entry ], [ %previous, %sift ]
                  %has_parent = icmp ugt i64 %parent, 0
                  br i1 %has_parent, label %sift, label %built
                sift:
                  %previous = sub i64 %parent, 1
                  call void @{{name}}_sift(ptr %data, i64 %previous, i64 %count{{context}})
                  br label %build
                built:
                  %last = sub i64 %count, 1
                  br label %extract
                extract:
                  %end = phi i64 [ %last, %built ], [ %next, %swap ]
                  %more = icmp sgt i64 %end, 0
                  br i1 %more, label %swap, label %done
                swap:
                  %last_ptr = getelementptr {{scalar}}, ptr %data, i64 %end
                  %first = load {{scalar}}, ptr %data, align 1
                  %last_value = load {{scalar}}, ptr %last_ptr, align 1
                  store {{scalar}} %last_value, ptr %data, align 1
                  store {{scalar}} %first, ptr %last_ptr, align 1
                  call void @{{name}}_sift(ptr %data, i64 0, i64 %end{{context}})
                  %next = sub i64 %end, 1
                  br label %extract
                done:
                  ret void
                }
                define internal { i64, i64 } @{{name}}_partition(ptr nocapture %data, i64 %count{{context}}) {{attributes}} {
                entry:
                  %last = sub i64 %count, 1
                  %middle = lshr i64 %count, 1
                  %middle_ptr = getelementptr {{scalar}}, ptr %data, i64 %middle
                  %last_ptr = getelementptr {{scalar}}, ptr %data, i64 %last
                  %first_value = load {{scalar}}, ptr %data, align 1
                  %middle_value = load {{scalar}}, ptr %middle_ptr, align 1
                  %last_value = load {{scalar}}, ptr %last_ptr, align 1
                  %ordered = call i1 @{{name}}_less({{scalar}} %first_value, {{scalar}} %middle_value{{context}})
                {{median}}
                  br label %partition
                partition:
                  %i = phi i64 [ 0, %entry ], [ %next, %swap ]
                  %j = phi i64 [ %last, %entry ], [ %previous, %swap ]
                  br label %left_scan
                left_scan:
                  %left = phi i64 [ %i, %partition ], [ %left_next, %left_advance ]
                  %left_valid = icmp sle i64 %left, %j
                  br i1 %left_valid, label %left_read, label %split
                left_read:
                  %left_ptr = getelementptr {{scalar}}, ptr %data, i64 %left
                  %left_value = load {{scalar}}, ptr %left_ptr, align 1
                  %left_less = call i1 @{{name}}_less({{scalar}} %left_value, {{scalar}} %pivot{{context}})
                  br i1 %left_less, label %left_advance, label %right_scan
                left_advance:
                  %left_next = add i64 %left, 1
                  br label %left_scan
                right_scan:
                  %right = phi i64 [ %j, %left_read ], [ %right_previous, %right_advance ]
                  %right_valid = icmp sge i64 %right, %left
                  br i1 %right_valid, label %right_read, label %split
                right_read:
                  %right_ptr = getelementptr {{scalar}}, ptr %data, i64 %right
                  %right_value = load {{scalar}}, ptr %right_ptr, align 1
                  %right_greater = call i1 @{{name}}_less({{scalar}} %pivot, {{scalar}} %right_value{{context}})
                  br i1 %right_greater, label %right_advance, label %swap
                right_advance:
                  %right_previous = sub i64 %right, 1
                  br label %right_scan
                swap:
                  store {{scalar}} %right_value, ptr %left_ptr, align 1
                  store {{scalar}} %left_value, ptr %right_ptr, align 1
                  %next = add i64 %left, 1
                  %previous = sub i64 %right, 1
                  %more = icmp sle i64 %next, %previous
                  br i1 %more, label %partition, label %split
                split:
                  %final_left = phi i64 [ %left, %left_scan ], [ %left, %right_scan ], [ %next, %swap ]
                  %final_right = phi i64 [ %j, %left_scan ], [ %right, %right_scan ], [ %previous, %swap ]
                  %left_count = add i64 %final_right, 1
                  %result_left = insertvalue { i64, i64 } poison, i64 %left_count, 0
                  %result = insertvalue { i64, i64 } %result_left, i64 %final_left, 1
                  ret { i64, i64 } %result
                }
                define internal void @{{name}}_intro(ptr nocapture %initial_data, i64 %initial_count, i32 %initial_depth{{context}}) {{attributes}} {
                entry:
                  br label %loop
                loop:
                  %data = phi ptr [ %initial_data, %entry ], [ %tail_data, %tail ]
                  %count = phi i64 [ %initial_count, %entry ], [ %tail_count, %tail ]
                  %depth = phi i32 [ %initial_depth, %entry ], [ %next_depth, %tail ]
                  %small = icmp ule i64 %count, 16
                  br i1 %small, label %insertion, label %limit
                limit:
                  %exhausted = icmp eq i32 %depth, 0
                  br i1 %exhausted, label %heap, label %partition
                partition:
                  %parts = call { i64, i64 } @{{name}}_partition(ptr %data, i64 %count{{context}})
                  %left_count = extractvalue { i64, i64 } %parts, 0
                  %right_start = extractvalue { i64, i64 } %parts, 1
                  %right_count = sub i64 %count, %right_start
                  %right_data = getelementptr {{scalar}}, ptr %data, i64 %right_start
                  %next_depth = sub i32 %depth, 1
                  %left_smaller = icmp ult i64 %left_count, %right_count
                  br i1 %left_smaller, label %left, label %right
                left:
                  call void @{{name}}_intro(ptr %data, i64 %left_count, i32 %next_depth{{context}})
                  br label %tail
                right:
                  call void @{{name}}_intro(ptr %right_data, i64 %right_count, i32 %next_depth{{context}})
                  br label %tail
                tail:
                  %tail_data = select i1 %left_smaller, ptr %right_data, ptr %data
                  %tail_count = select i1 %left_smaller, i64 %right_count, i64 %left_count
                  br label %loop
                insertion:
                  call void @{{name}}_insertion(ptr %data, i64 %count{{context}})
                  ret void
                heap:
                  call void @{{name}}_heap(ptr %data, i64 %count{{context}})
                  ret void
                }
                define internal void @{{name}}(ptr nocapture %data, i32 %length{{rootContext}}) {{attributes}} {
                entry:
                {{rootState}}
                  %count = zext i32 %length to i64
                  %small = icmp ule i32 %length, 16
                  br i1 %small, label %insertion, label %depth_loop
                depth_loop:
                  %remaining = phi i32 [ %length, %entry ], [ %half, %depth_next ]
                  %depth = phi i32 [ 0, %entry ], [ %next_depth, %depth_next ]
                  %more = icmp ugt i32 %remaining, 1
                  br i1 %more, label %depth_next, label %intro
                depth_next:
                  %half = lshr i32 %remaining, 1
                  %next_depth = add i32 %depth, 2
                  br label %depth_loop
                intro:
                  call void @{{name}}_intro(ptr %data, i64 %count, i32 %depth{{context}})
                  ret void
                insertion:
                  call void @{{name}}_insertion(ptr %data, i64 %count{{context}})
                  ret void
                }
                """);
        }
    }
}
