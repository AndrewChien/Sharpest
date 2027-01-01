namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private static string FloatingLiteral(long bits, TypeSymbol type) => "0x" +
        unchecked((ulong)(type == TypeSymbol.Float ? BitConverter.DoubleToInt64Bits(NumericTypes.Decode(bits, type)) : bits)).ToString("X16");

    private void EmitFloatingDeclarations(LirProgram program)
    {
        var instructions = program.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Instructions).ToArray();
        if (program.LayoutTypes.Any(NumericTypes.IsFloating)) Line("@_fltused = global i32 0");
        EmitFloatingMathDeclarations(instructions);
        foreach (var unary in instructions.OfType<LirUnary>().Where(u => u.Operator == UnaryOperator.FloatConvert &&
            NumericTypes.IsFloating(u.Operand.Type) && !NumericTypes.IsFloating(u.Target.Type)))
        {
            var target = IntegerTypes.Storage(unary.Target.Type);
            var storage = !unary.IsChecked && IntegerTypes.IsNarrow(target) ? TypeSymbol.Int : target;
            floatingConversions.Add((!IntegerTypes.IsSigned(storage), Type(storage), Type(unary.Operand.Type)));
        }
        foreach (var (unsigned, target, source) in floatingConversions)
            Line($"declare {target} @llvm.fpto{(unsigned ? "ui" : "si")}.sat.{target}.{(source == "float" ? "f32" : "f64")}({source})");
        if (instructions.OfType<LirBinary>().Any(b => b.Operator == BinaryOperator.Remainder && NumericTypes.IsFloating(b.Left.Type)))
            EmitFloatingRemainderRuntime();
    }

    private readonly HashSet<(bool Unsigned, string Target, string Source)> floatingConversions = [];

    private void EmitFloatingBinary(LirBinary binary, string left, string right)
    {
        var type = Type(binary.Left.Type);
        if (binary.Operator == BinaryOperator.Remainder)
        {
            if (type == "float")
            {
                left = Register($"fpext float {left} to double");
                right = Register($"fpext float {right} to double");
            }
            var result = Register($"call double @sharpest_fmod(double {left}, double {right})");
            Store(binary.Target, type == "float" ? Register($"fptrunc double {result} to float") : result);
            return;
        }
        var opcode = binary.Operator switch
        {
            BinaryOperator.Add => "fadd", BinaryOperator.Subtract => "fsub", BinaryOperator.Multiply => "fmul", BinaryOperator.Divide => "fdiv",
            BinaryOperator.Equal => "fcmp oeq", BinaryOperator.NotEqual => "fcmp une",
            BinaryOperator.Less => "fcmp olt", BinaryOperator.LessOrEqual => "fcmp ole",
            BinaryOperator.Greater => "fcmp ogt", BinaryOperator.GreaterOrEqual => "fcmp oge",
            _ => throw new InvalidOperationException("Unsupported floating-point operator.")
        };
        Store(binary.Target, Register($"{opcode} {type} {left}, {right}"));
    }

    private bool EmitFloatingUnary(LirUnary unary, string operand)
    {
        var source = IntegerTypes.Storage(unary.Operand.Type);
        var target = IntegerTypes.Storage(unary.Target.Type);
        var sourceType = Type(source);
        var targetType = Type(target);
        if (unary.Operator == UnaryOperator.BitCast)
        {
            Store(unary.Target, Register($"bitcast {sourceType} {operand} to {targetType}"));
            return true;
        }
        if (unary.Operator == UnaryOperator.FloatConvert)
        {
            string result;
            if (NumericTypes.IsFloating(source) && NumericTypes.IsFloating(target))
                result = source == target ? operand : Register($"{(target == TypeSymbol.Double ? "fpext" : "fptrunc")} {sourceType} {operand} to {targetType}");
            else if (NumericTypes.IsFloating(target))
                result = Register($"{(IntegerTypes.IsSigned(source) ? "sitofp" : "uitofp")} {sourceType} {operand} to {targetType}");
            else
            {
                if (unary.IsChecked)
                {
                    // Range checks apply after truncation toward zero. At large
                    // boundaries the adjacent fraction cannot be represented.
                    var minimum = IntegerTypes.Minimum(target);
                    var maximum = IntegerTypes.Maximum(target);
                    var lower = (double)(minimum - 1);
                    var lowerInclusive = NumericTypes.Decode(NumericTypes.Encode(lower, source), source) == (double)minimum;
                    var low = Register($"fcmp {(lowerInclusive ? "oge" : "ogt")} {sourceType} {operand}, {FloatingLiteral(NumericTypes.Encode(lower, source), source)}");
                    var high = Register($"fcmp olt {sourceType} {operand}, {FloatingLiteral(NumericTypes.Encode((double)(maximum + 1), source), source)}");
                    EmitOverflowGuard(Register($"xor i1 {Register($"and i1 {low}, {high}")}, true"));
                }
                var storage = !unary.IsChecked && IntegerTypes.IsNarrow(target) ? TypeSymbol.Int : target;
                var storageType = Type(storage);
                result = Register($"call {storageType} @llvm.fpto{(!IntegerTypes.IsSigned(storage) ? "ui" : "si")}.sat.{storageType}.{(sourceType == "float" ? "f32" : "f64")}({sourceType} {operand})");
                if (storageType != targetType) result = Register($"trunc {storageType} {result} to {targetType}");
            }
            Store(unary.Target, result);
            return true;
        }
        if (!NumericTypes.IsFloating(source)) return false;
        if (unary.Operator == UnaryOperator.Negate)
        {
            Store(unary.Target, Register($"fneg {sourceType} {operand}"));
            return true;
        }
        if (unary.Operator == UnaryOperator.Identity) return false;
        if (FloatingMath.IsOperation(unary.Operator))
        {
            EmitFloatingMathUnary(unary, operand);
            return true;
        }
        var bitsType = source == TypeSymbol.Float ? "i32" : "i64";
        var magnitudeMask = source == TypeSymbol.Float ? "2147483647" : "9223372036854775807";
        var infinity = source == TypeSymbol.Float ? "2139095040" : "9218868437227405312";
        var bits = Register($"bitcast {sourceType} {operand} to {bitsType}");
        var magnitude = Register($"and {bitsType} {bits}, {magnitudeMask}");
        string value;
        switch (unary.Operator)
        {
            case UnaryOperator.FloatIsNaN: value = Register($"icmp ugt {bitsType} {magnitude}, {infinity}"); break;
            case UnaryOperator.FloatIsNegative: value = Register($"icmp slt {bitsType} {bits}, 0"); break;
            case UnaryOperator.FloatIsFinite: value = Register($"icmp ult {bitsType} {magnitude}, {infinity}"); break;
            case UnaryOperator.FloatIsInfinity: value = Register($"icmp eq {bitsType} {magnitude}, {infinity}"); break;
            case UnaryOperator.FloatHash:
                var nan = Register($"icmp ugt {bitsType} {magnitude}, {infinity}");
                var normalized = Register($"select i1 {nan}, {bitsType} {(source == TypeSymbol.Float ? "2143289344" : "9221120237041090560")}, {bitsType} {bits}");
                var zero = Register($"icmp eq {bitsType} {magnitude}, 0");
                normalized = Register($"select i1 {zero}, {bitsType} 0, {bitsType} {normalized}");
                value = source == TypeSymbol.Float ? normalized : Register($"trunc i64 {Register($"xor i64 {normalized}, {Register($"lshr i64 {normalized}, 32")}")} to i32");
                break;
            default: throw new InvalidOperationException("Unsupported floating-point unary operator.");
        }
        Store(unary.Target, value);
        return true;
    }

    private void EmitFloatingRemainderRuntime()
    {
        // Binary significand division is exact, retains signed zero, and avoids
        // a CRT fmod dependency. Float inputs are exact when widened to double.
        Line("""
            define internal double @sharpest_fmod(double %x, double %y) nounwind memory(none) {
            entry:
              %xb = bitcast double %x to i64
              %yb = bitcast double %y to i64
              %sign = and i64 %xb, -9223372036854775808
              %ax = and i64 %xb, 9223372036854775807
              %ay = and i64 %yb, 9223372036854775807
              %x_invalid = icmp uge i64 %ax, 9218868437227405312
              %y_nan = icmp ugt i64 %ay, 9218868437227405312
              %y_zero = icmp eq i64 %ay, 0
              %invalid0 = or i1 %x_invalid, %y_nan
              %invalid = or i1 %invalid0, %y_zero
              br i1 %invalid, label %nan, label %compare
            nan:
              ret double 0x7FF8000000000000
            compare:
              %less = icmp ult i64 %ax, %ay
              br i1 %less, label %original, label %equal_test
            original:
              ret double %x
            equal_test:
              %equal = icmp eq i64 %ax, %ay
              br i1 %equal, label %zero, label %prepare
            zero:
              %signed_zero = bitcast i64 %sign to double
              ret double %signed_zero
            prepare:
              %xe64 = lshr i64 %ax, 52
              %ye64 = lshr i64 %ay, 52
              %xe0 = trunc i64 %xe64 to i32
              %ye0 = trunc i64 %ye64 to i32
              %xs = icmp eq i32 %xe0, 0
              %ys = icmp eq i32 %ye0, 0
              %xm0 = and i64 %ax, 4503599627370495
              %ym0 = and i64 %ay, 4503599627370495
              %xm1 = or i64 %xm0, 4503599627370496
              %ym1 = or i64 %ym0, 4503599627370496
              %xm_start = select i1 %xs, i64 %xm0, i64 %xm1
              %ym_start = select i1 %ys, i64 %ym0, i64 %ym1
              %xe_start = select i1 %xs, i32 1, i32 %xe0
              %ye_start = select i1 %ys, i32 1, i32 %ye0
              br label %normalize_x
            normalize_x:
              %xm = phi i64 [ %xm_start, %prepare ], [ %xm_next, %shift_x ]
              %xe = phi i32 [ %xe_start, %prepare ], [ %xe_next, %shift_x ]
              %xn = icmp uge i64 %xm, 4503599627370496
              br i1 %xn, label %normalize_y, label %shift_x
            shift_x:
              %xm_next = shl i64 %xm, 1
              %xe_next = sub i32 %xe, 1
              br label %normalize_x
            normalize_y:
              %ym = phi i64 [ %ym_start, %normalize_x ], [ %ym_next, %shift_y ]
              %ye = phi i32 [ %ye_start, %normalize_x ], [ %ye_next, %shift_y ]
              %yn = icmp uge i64 %ym, 4503599627370496
              br i1 %yn, label %divide, label %shift_y
            shift_y:
              %ym_next = shl i64 %ym, 1
              %ye_next = sub i32 %ye, 1
              br label %normalize_y
            divide:
              %remainder = phi i64 [ %xm, %normalize_y ], [ %shifted, %advance ]
              %exponent = phi i32 [ %xe, %normalize_y ], [ %decreased, %advance ]
              %ge = icmp uge i64 %remainder, %ym
              %difference = sub i64 %remainder, %ym
              %selected = select i1 %ge, i64 %difference, i64 %remainder
              %empty = icmp eq i64 %selected, 0
              br i1 %empty, label %zero, label %continue
            continue:
              %last = icmp eq i32 %exponent, %ye
              br i1 %last, label %normalize_result, label %advance
            advance:
              %shifted = shl i64 %selected, 1
              %decreased = sub i32 %exponent, 1
              br label %divide
            normalize_result:
              %rm = phi i64 [ %selected, %continue ], [ %rm_next, %shift_result ]
              %re = phi i32 [ %ye, %continue ], [ %re_next, %shift_result ]
              %rn = icmp uge i64 %rm, 4503599627370496
              br i1 %rn, label %encode, label %shift_result
            shift_result:
              %rm_next = shl i64 %rm, 1
              %re_next = sub i32 %re, 1
              br label %normalize_result
            encode:
              %normal = icmp sgt i32 %re, 0
              br i1 %normal, label %normal_bits, label %subnormal_bits
            normal_bits:
              %fraction = sub i64 %rm, 4503599627370496
              %wide_exponent = zext i32 %re to i64
              %encoded_exponent = shl i64 %wide_exponent, 52
              %normal_value = or i64 %fraction, %encoded_exponent
              br label %finish
            subnormal_bits:
              %shift32 = sub i32 1, %re
              %shift64 = zext i32 %shift32 to i64
              %subnormal_value = lshr i64 %rm, %shift64
              br label %finish
            finish:
              %magnitude = phi i64 [ %normal_value, %normal_bits ], [ %subnormal_value, %subnormal_bits ]
              %result_bits = or i64 %magnitude, %sign
              %result = bitcast i64 %result_bits to double
              ret double %result
            }
            """);
    }
}
