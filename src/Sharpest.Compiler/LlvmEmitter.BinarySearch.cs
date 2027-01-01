namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private static string BinarySearchStorage(TypeSymbol element) => element == TypeSymbol.Bool ? "i8" : Type(element);
    private static string BinarySearchKind(TypeSymbol element) => BinarySearchStorage(element) +
        (NumericTypes.IsFloating(element) ? "" : IntegerTypes.IsSigned(element) ? "_s" : "_u");

    private void EmitBinarySearch(LirBinarySearch search)
    {
        var element = ((SpanTypeSymbol)search.Source.Type).ElementType;
        var handle = Register($"load %sharpest.array, ptr {Address(search.Source)}");
        var pointer = Register($"extractvalue %sharpest.array {handle}, 0");
        var length = Register($"extractvalue %sharpest.array {handle}, 1");
        var value = Read(search.Value);
        if (element == TypeSymbol.Bool) value = Register($"zext i1 {value} to i8");
        Store(search.Target, Register($"call i32 @sharpest_binary_search_{BinarySearchKind(element)}(ptr {pointer}, i32 {length}, {BinarySearchStorage(element)} {value})"));
    }

    private void EmitBinarySearchHelpers(LirProgram program)
    {
        var elements = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirBinarySearch>().Select(s => ((SpanTypeSymbol)s.Source.Type).ElementType)
            .DistinctBy(BinarySearchKind).OrderBy(BinarySearchKind);
        foreach (var element in elements)
        {
            var scalar = BinarySearchStorage(element);
            Line($"define internal i32 @sharpest_binary_search_{BinarySearchKind(element)}(ptr nocapture readonly %data, i32 %length, {scalar} %value) alwaysinline nounwind willreturn memory(argmem: read) {{");
            Line("entry:");
            Line("  %size = zext i32 %length to i64");
            Line("  %last = sub i64 %size, 1");
            Line("  br label %search");
            Line("search:");
            Line("  %low = phi i64 [ 0, %entry ], [ %next, %right ], [ %low, %left ]");
            Line("  %high = phi i64 [ %last, %entry ], [ %high, %right ], [ %previous, %left ]");
            Line("  %more = icmp sle i64 %low, %high");
            Line("  br i1 %more, label %compare, label %missing");
            Line("compare:");
            Line("  %distance = sub i64 %high, %low");
            Line("  %half = lshr i64 %distance, 1");
            Line("  %middle = add i64 %low, %half");
            Line($"  %address = getelementptr {scalar}, ptr %data, i64 %middle");
            Line($"  %item = load {scalar}, ptr %address, align 1");
            if (NumericTypes.IsFloating(element))
            {
                Line($"  %ordered_less = fcmp olt {scalar} %item, %value");
                Line($"  %ordered_greater = fcmp ogt {scalar} %item, %value");
                Line($"  %item_nan = fcmp uno {scalar} %item, %item");
                Line($"  %value_nan = fcmp uno {scalar} %value, %value");
                Line("  %item_number = xor i1 %item_nan, true");
                Line("  %value_number = xor i1 %value_nan, true");
                Line("  %nan_first = and i1 %item_nan, %value_number");
                Line("  %nan_last = and i1 %item_number, %value_nan");
                Line("  %less = or i1 %ordered_less, %nan_first");
                Line("  %greater = or i1 %ordered_greater, %nan_last");
            }
            else
            {
                var sign = IntegerTypes.IsSigned(element) ? "s" : "u";
                Line($"  %less = icmp {sign}lt {scalar} %item, %value");
                Line($"  %greater = icmp {sign}gt {scalar} %item, %value");
            }
            Line("  br i1 %less, label %right, label %test_equal");
            Line("test_equal:");
            Line("  br i1 %greater, label %left, label %found");
            Line("right:");
            Line("  %next = add i64 %middle, 1");
            Line("  br label %search");
            Line("left:");
            Line("  %previous = sub i64 %middle, 1");
            Line("  br label %search");
            Line("found:");
            Line("  %result = trunc i64 %middle to i32");
            Line("  ret i32 %result");
            Line("missing:");
            Line("  %insertion = trunc i64 %low to i32");
            Line("  %complement = xor i32 %insertion, -1");
            Line("  ret i32 %complement");
            Line("}");
        }
    }
}
