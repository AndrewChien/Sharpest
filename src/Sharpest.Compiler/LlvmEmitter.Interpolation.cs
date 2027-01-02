namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitInterpolationRuntime(LirProgram program)
    {
        var scalars = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
            .OfType<LirStringInterpolation>().SelectMany(t => t.Inputs).Select(p => p.Type)
            .Concat(program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions)
                .OfType<LirConsoleWrite>().Select(output => output.Source.Type).Where(type => type != TypeSymbol.String)).ToHashSet();
        if (scalars.Contains(TypeSymbol.Bool))
        {
            Line("@sharpest_format_true = private unnamed_addr constant [4 x i8] c\"True\", align 1");
            Line("@sharpest_format_false = private unnamed_addr constant [5 x i8] c\"False\", align 1");
        }
        if (scalars.Any(IntegerTypes.Is64)) EmitInt64InterpolationRuntime();
        if (!scalars.Any(type => IntegerTypes.IsInteger(type) && type != TypeSymbol.Char && !IntegerTypes.Is64(type))) return;
        Line("define internal i32 @sharpest_decimal_length(i32 %value, i1 %signed) {");
        Line("  %below_zero = icmp slt i32 %value, 0");
        Line("  %negative = and i1 %below_zero, %signed");
        Line("  %negated = sub i32 0, %value");
        Line("  %magnitude = select i1 %negative, i32 %negated, i32 %value");
        Line("  %sign = zext i1 %negative to i32");
        Line("  %length0 = add nuw i32 %sign, 1");
        int threshold = 10;
        for (int i = 1; i <= 9; i++)
        {
            Line($"  %above{i} = icmp uge i32 %magnitude, {threshold}");
            Line($"  %digit{i} = zext i1 %above{i} to i32");
            Line($"  %length{i} = add nuw i32 %length{i - 1}, %digit{i}");
            if (i != 9) threshold *= 10;
        }
        Line("  ret i32 %length9");
        Line("}");
        Line("""
            define internal void @sharpest_write_decimal(ptr %target, i32 %value, i32 %length, i1 %signed) {
            entry:
              %below_zero = icmp slt i32 %value, 0
              %negative = and i1 %below_zero, %signed
              %negated = sub i32 0, %value
              %magnitude = select i1 %negative, i32 %negated, i32 %value
              br label %digits
            digits:
              %remaining = phi i32 [ %magnitude, %entry ], [ %next, %digits ]
              %position = phi i32 [ %length, %entry ], [ %index, %digits ]
              %index = sub nuw i32 %position, 1
              %digit = urem i32 %remaining, 10
              %ascii = add nuw i32 %digit, 48
              %byte = trunc i32 %ascii to i8
              %address = getelementptr i8, ptr %target, i32 %index
              store i8 %byte, ptr %address
              %next = udiv i32 %remaining, 10
              %more = icmp ne i32 %next, 0
              br i1 %more, label %digits, label %sign
            sign:
              br i1 %negative, label %minus, label %done
            minus:
              store i8 45, ptr %target
              br label %done
            done:
              ret void
            }
            """);
    }

    private void EmitStringInterpolation(LirStringInterpolation text)
    {
        var parts = new List<(TypeSymbol Type, string Value, string Length)>();
        string total = "0";
        foreach (var part in text.Parts)
        {
            TypeSymbol type;
            string value, length;
            if (part.Text is { } source)
            {
                type = TypeSymbol.String;
                var header = Register($"load %sharpest.string, ptr {Address(source)}");
                value = Register($"extractvalue %sharpest.string {header}, 0");
                length = Register($"extractvalue %sharpest.string {header}, 1");
            }
            else
            {
                var scalar = part.Value!.Value;
                type = scalar.Type;
                value = Read(scalar);
                if (type == TypeSymbol.Bool)
                {
                    length = Register($"select i1 {value}, i32 4, i32 5");
                    value = Register($"select i1 {value}, ptr @sharpest_format_true, ptr @sharpest_format_false");
                    type = TypeSymbol.String;
                }
                else
                {
                    if (IntegerTypes.IsNarrow(type)) value = Register($"{(IntegerTypes.IsSigned(type) ? "sext" : "zext")} {Type(type)} {value} to i32");
                    if (type == TypeSymbol.Char)
                    {
                        var surrogate = Register($"sub i32 {value}, 55296");
                        PanicIf(Register($"icmp ult i32 {surrogate}, 2048"));
                        var ascii = Register($"icmp ult i32 {value}, 128");
                        var twoBytes = Register($"icmp ult i32 {value}, 2048");
                        var extended = Register($"select i1 {twoBytes}, i32 2, i32 3");
                        length = Register($"select i1 {ascii}, i32 1, i32 {extended}");
                    }
                    else length = Register($"call i32 @sharpest_decimal_length{(IntegerTypes.Is64(type) ? "_i64" : "")}({(IntegerTypes.Is64(type) ? "i64" : "i32")} {value}, i1 {(IntegerTypes.IsUnsigned(type) ? "false" : "true")})");
                }
            }
            parts.Add((type, value, length));
            var wide = Register($"zext i32 {length} to i64");
            total = Register($"add nuw i64 {total}, {wide}");
            PanicIf(Register($"icmp ugt i64 {total}, 2147483647"));
        }
        var id = guard++;
        Store(text.Target, "zeroinitializer");
        var empty = Register($"icmp eq i64 {total}, 0");
        Line($"  br i1 {empty}, label %format_done{id}, label %format_alloc{id}");
        Line($"format_alloc{id}:");
        var data = Register($"call ptr @sharpest_alloc_uninit(i64 {total})");
        string offset = "0";
        foreach (var part in parts)
        {
            var target = Register($"getelementptr i8, ptr {data}, i64 {offset}");
            var wide = Register($"zext i32 {part.Length} to i64");
            if (part.Type == TypeSymbol.String)
                Line($"  call void @llvm.memcpy.p0.p0.i64(ptr {target}, ptr {part.Value}, i64 {wide}, i1 false)");
            else if (part.Type == TypeSymbol.Char) EmitInterpolatedChar(target, part.Value);
            else Line($"  call void @sharpest_write_decimal{(IntegerTypes.Is64(part.Type) ? "_i64" : "")}(ptr {target}, {(IntegerTypes.Is64(part.Type) ? "i64" : "i32")} {part.Value}, i32 {part.Length}, i1 {(IntegerTypes.IsUnsigned(part.Type) ? "false" : "true")})");
            offset = Register($"add nuw i64 {offset}, {wide}");
        }
        var size = Register($"trunc i64 {total} to i32");
        var pointer = Register($"insertvalue %sharpest.string zeroinitializer, ptr {data}, 0");
        var lengthValue = Register($"insertvalue %sharpest.string {pointer}, i32 {size}, 1");
        var result = Register($"insertvalue %sharpest.string {lengthValue}, i32 {size}, 2");
        Store(text.Target, result);
        Line($"  br label %format_done{id}");
        Line($"format_done{id}:");
    }

    private void EmitInterpolatedChar(string target, string value)
    {
        var id = guard++;
        var ascii = Register($"icmp ult i32 {value}, 128");
        Line($"  br i1 {ascii}, label %format_ascii{id}, label %format_extended{id}");
        Line($"format_ascii{id}:");
        Byte(value, 0);
        Line($"  br label %format_char_done{id}");
        Line($"format_extended{id}:");
        var two = Register($"icmp ult i32 {value}, 2048");
        Line($"  br i1 {two}, label %format_two{id}, label %format_three{id}");
        Line($"format_two{id}:");
        Byte(Register($"or i32 {Register($"lshr i32 {value}, 6")}, 192"), 0);
        Byte(Continuation(value), 1);
        Line($"  br label %format_char_done{id}");
        Line($"format_three{id}:");
        Byte(Register($"or i32 {Register($"lshr i32 {value}, 12")}, 224"), 0);
        Byte(Continuation(Register($"lshr i32 {value}, 6")), 1);
        Byte(Continuation(value), 2);
        Line($"  br label %format_char_done{id}");
        Line($"format_char_done{id}:");

        string Continuation(string bits) => Register($"or i32 {Register($"and i32 {bits}, 63")}, 128");
        void Byte(string bits, int offset)
        {
            var address = offset == 0 ? target : Register($"getelementptr i8, ptr {target}, i32 {offset}");
            var octet = Register($"trunc i32 {bits} to i8");
            Line($"  store i8 {octet}, ptr {address}");
        }
    }
}
