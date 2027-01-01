namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitInt64InterpolationRuntime()
    {
        Line("define internal i32 @sharpest_decimal_length_i64(i64 %value, i1 %signed) {");
        Line("  %below_zero = icmp slt i64 %value, 0");
        Line("  %negative = and i1 %below_zero, %signed");
        Line("  %negated = sub i64 0, %value");
        Line("  %magnitude = select i1 %negative, i64 %negated, i64 %value");
        Line("  %sign = zext i1 %negative to i32");
        Line("  %length0 = add nuw i32 %sign, 1");
        ulong threshold = 10;
        for (int i = 1; i <= 19; i++)
        {
            Line($"  %above{i} = icmp uge i64 %magnitude, {threshold}");
            Line($"  %digit{i} = zext i1 %above{i} to i32");
            Line($"  %length{i} = add nuw i32 %length{i - 1}, %digit{i}");
            if (i != 19) threshold *= 10;
        }
        Line("  ret i32 %length19");
        Line("}");
        Line("""
            define internal void @sharpest_write_decimal_i64(ptr %target, i64 %value, i32 %length, i1 %signed) {
            entry:
              %below_zero = icmp slt i64 %value, 0
              %negative = and i1 %below_zero, %signed
              %negated = sub i64 0, %value
              %magnitude = select i1 %negative, i64 %negated, i64 %value
              br label %digits
            digits:
              %remaining = phi i64 [ %magnitude, %entry ], [ %next, %digits ]
              %position = phi i32 [ %length, %entry ], [ %index, %digits ]
              %index = sub nuw i32 %position, 1
              %digit = urem i64 %remaining, 10
              %ascii = add nuw i64 %digit, 48
              %byte = trunc i64 %ascii to i8
              %address = getelementptr i8, ptr %target, i32 %index
              store i8 %byte, ptr %address
              %next = udiv i64 %remaining, 10
              %more = icmp ne i64 %next, 0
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
}
