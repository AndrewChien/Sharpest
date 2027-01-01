namespace Sharpest.Compiler;

internal sealed partial class LlvmEmitter
{
    private void EmitFloatingMathDeclarations(IReadOnlyList<LirInstruction> instructions)
    {
        var unary = instructions.OfType<LirUnary>().Where(value => FloatingMath.IsOperation(value.Operator)).ToArray();
        foreach (var (operation, type) in unary.Where(value => value.Operator is UnaryOperator.FloatAbs or UnaryOperator.FloatSqrt)
            .Select(value => (value.Operator, value.Operand.Type)).Distinct())
        {
            var intrinsic = operation == UnaryOperator.FloatAbs ? "fabs" : "sqrt";
            Line($"declare {Type(type)} @llvm.{intrinsic}.{(type == TypeSymbol.Float ? "f32" : "f64")}({Type(type)})");
        }
        foreach (var type in unary.Where(value => value.Operator is UnaryOperator.FloatBitIncrement or UnaryOperator.FloatBitDecrement)
            .Select(value => value.Operand.Type).Distinct())
            EmitFloatingStepHelper(type);
        foreach (var type in unary.Where(value => FloatingMath.RoundingMode(value.Operator) is not null).Select(value => value.Operand.Type).Distinct())
            EmitFloatingRoundHelper(type);
    }

    private void EmitFloatingMathUnary(LirUnary unary, string operand)
    {
        var type = Type(unary.Operand.Type);
        if (unary.Operator is UnaryOperator.FloatBitIncrement or UnaryOperator.FloatBitDecrement)
        {
            var decrement = unary.Operator == UnaryOperator.FloatBitDecrement ? "true" : "false";
            Store(unary.Target, Register($"call {type} @sharpest_step_{type}({type} {operand}, i1 {decrement})"));
            return;
        }
        if (FloatingMath.RoundingMode(unary.Operator) is { } mode)
        {
            Store(unary.Target, Register($"call {type} @sharpest_round_{type}({type} {operand}, i32 {mode})"));
            return;
        }
        if (unary.Operator == UnaryOperator.FloatSign)
        {
            EmitOverflowGuard(Register($"fcmp uno {type} {operand}, {operand}"));
            var negative = Register($"fcmp olt {type} {operand}, 0.0");
            var positive = Register($"fcmp ogt {type} {operand}, 0.0");
            Store(unary.Target, Register($"select i1 {negative}, i32 -1, i32 {Register($"select i1 {positive}, i32 1, i32 0")}"));
            return;
        }
        var intrinsic = unary.Operator == UnaryOperator.FloatAbs ? "fabs" : "sqrt";
        Store(unary.Target, Register($"call {type} @llvm.{intrinsic}.{(type == "float" ? "f32" : "f64")}({type} {operand})"));
    }

    private void EmitFloatingRoundHelper(TypeSymbol type)
    {
        var single = type == TypeSymbol.Float;
        var scalar = Type(type);
        var bits = single ? "i32" : "i64";
        var mantissa = single ? 23 : 52;
        var bias = single ? 127 : 1023;
        var sign = single ? 0x80000000UL : 0x8000000000000000UL;
        var mask = sign - 1;
        var one = (ulong)bias << mantissa;
        var half = (ulong)(bias - 1) << mantissa;
        var integral = (ulong)(bias + mantissa) << mantissa;
        Line($"define internal {scalar} @sharpest_round_{scalar}({scalar} %value, i32 %mode) alwaysinline nounwind willreturn memory(none) {{");
        Line("entry:");
        Line($"  %raw = bitcast {scalar} %value to {bits}");
        Line($"  %sign = and {bits} %raw, {sign}");
        Line($"  %magnitude = and {bits} %raw, {mask}");
        Line($"  %large = icmp uge {bits} %magnitude, {integral}");
        Line("  br i1 %large, label %unchanged, label %finite");
        Line("unchanged:");
        Line($"  ret {scalar} %value");
        Line("finite:");
        Line($"  %negative = icmp ne {bits} %sign, 0");
        Line("  %positive = xor i1 %negative, true");
        Line("  %floor = icmp eq i32 %mode, 0");
        Line("  %ceiling = icmp eq i32 %mode, 1");
        Line("  %nearest = icmp eq i32 %mode, 3");
        Line($"  %small = icmp ult {bits} %magnitude, {one}");
        Line("  br i1 %small, label %fraction, label %mixed");
        Line("fraction:");
        Line($"  %nonzero = icmp ne {bits} %magnitude, 0");
        Line("  %small_floor = and i1 %negative, %nonzero");
        Line("  %small_ceiling = and i1 %positive, %nonzero");
        Line($"  %small_round = icmp ugt {bits} %magnitude, {half}");
        EmitIncrement("small", "%small_floor", "%small_ceiling", "%small_round");
        Line($"  %small_magnitude = select i1 %small_increment, {bits} {one}, {bits} 0");
        Line($"  %small_bits = or {bits} %sign, %small_magnitude");
        Line($"  %small_value = bitcast {bits} %small_bits to {scalar}");
        Line($"  ret {scalar} %small_value");
        Line("mixed:");
        Line($"  %exponent_bits = lshr {bits} %magnitude, {mantissa}");
        Line($"  %exponent = sub {bits} %exponent_bits, {bias}");
        Line($"  %shift = sub {bits} {mantissa}, %exponent");
        // The control-flow checks prove 1 <= shift <= mantissa, excluding poison.
        Line($"  %unit = shl {bits} 1, %shift");
        Line($"  %fraction_mask = sub {bits} %unit, 1");
        Line($"  %fraction_bits = and {bits} %magnitude, %fraction_mask");
        Line($"  %inverse_mask = xor {bits} %fraction_mask, -1");
        Line($"  %base = and {bits} %magnitude, %inverse_mask");
        Line($"  %has_fraction = icmp ne {bits} %fraction_bits, 0");
        Line("  %mixed_floor = and i1 %negative, %has_fraction");
        Line("  %mixed_ceiling = and i1 %positive, %has_fraction");
        Line($"  %midpoint = lshr {bits} %unit, 1");
        Line($"  %above = icmp ugt {bits} %fraction_bits, %midpoint");
        Line($"  %tie = icmp eq {bits} %fraction_bits, %midpoint");
        Line($"  %odd_bits = and {bits} %base, %unit");
        Line($"  %odd = icmp ne {bits} %odd_bits, 0");
        Line("  %tie_odd = and i1 %tie, %odd");
        Line("  %mixed_round = or i1 %above, %tie_odd");
        EmitIncrement("mixed", "%mixed_floor", "%mixed_ceiling", "%mixed_round");
        Line($"  %adjustment = select i1 %mixed_increment, {bits} %unit, {bits} 0");
        Line($"  %rounded_magnitude = add {bits} %base, %adjustment");
        Line($"  %rounded_bits = or {bits} %rounded_magnitude, %sign");
        Line($"  %result = bitcast {bits} %rounded_bits to {scalar}");
        Line($"  ret {scalar} %result");
        Line("}");

        void EmitIncrement(string name, string floor, string ceiling, string round)
        {
            Line($"  %{name}_nearest = and i1 %nearest, {round}");
            Line($"  %{name}_directed = select i1 %ceiling, i1 {ceiling}, i1 %{name}_nearest");
            Line($"  %{name}_increment = select i1 %floor, i1 {floor}, i1 %{name}_directed");
        }
    }
}
